/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Net;
using System.Text.Json;
using GameApp.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameApp.Tests;

/// <summary>Exercises real loopback HTTP responses, input validation, and bounded request shutdown.</summary>
public sealed class DiagnosticsHttpServerTests
{
    /// <summary>Returns real snapshots and consistent JSON errors through the actual Kestrel listener.</summary>
    [Fact]
    public async Task HttpEndpointsReturnSnapshotsAndJsonErrors()
    {
        var requests = new DiagnosticRequestQueue();
        using var reader = new DiagnosticStateReader();
        reader.Update(DiagnosticTestScenario.CreateState(), 1, true, false);
        await using var server = new DiagnosticsHttpServer(requests, NullLogger.Instance, port: 0);
        await server.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(server.Address!), Timeout = TimeSpan.FromSeconds(10) };
        using var summary = await GetAsync(client, "/diagnostics/summary", requests, reader);
        Assert.Equal(HttpStatusCode.OK, summary.StatusCode);
        Assert.True(summary.Headers.CacheControl!.NoStore);
        Assert.Equal("application/json", summary.Content.Headers.ContentType!.MediaType);
        using var summaryJson = JsonDocument.Parse(await summary.Content.ReadAsStringAsync());
        Assert.True(summaryJson.RootElement.GetProperty("hasMatch").GetBoolean());

        using var snapshot = await GetAsync(client, "/diagnostics/snapshot?playerId=1", requests, reader);
        Assert.Equal(HttpStatusCode.OK, snapshot.StatusCode);
        using var json = JsonDocument.Parse(await snapshot.Content.ReadAsStringAsync());
        Assert.Equal("player", json.RootElement.GetProperty("perspective").GetString());
        var unit = json.RootElement.GetProperty("ownUnits")[0];
        using var entity = await GetAsync(client, "/diagnostics/entities/" + unit.GetProperty("id").GetString(), requests, reader);
        Assert.Equal(HttpStatusCode.OK, entity.StatusCode);
        using var entityJson = JsonDocument.Parse(await entity.Content.ReadAsStringAsync());
        Assert.Equal(100, entityJson.RootElement.GetProperty("entity").GetProperty("hitPoints").GetInt32());

        foreach (string path in new[] { "/diagnostics/snapshot?playerId=bad", "/diagnostics/snapshot?perspective=bad",
            "/diagnostics/entities/invalid" })
        {
            using var invalid = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            using var error = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync());
            Assert.True(error.RootElement.TryGetProperty("error", out _));
        }
        using var missing = await client.GetAsync("/unknown");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var write = await client.PostAsync("/diagnostics/snapshot", null);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, write.StatusCode);
        reader.Update(null, 0, false, false);
        using var noMatch = await GetAsync(client, "/diagnostics/snapshot", requests, reader);
        Assert.Equal(HttpStatusCode.Conflict, noMatch.StatusCode);
        requests.Stop();
    }

    /// <summary>Bounds pending work, skips cancelled captures, and releases waiting requests on shutdown.</summary>
    [Fact]
    public async Task QueueBoundsCancellationAndStopDoNotTouchGameState()
    {
        var requests = new DiagnosticRequestQueue();
        using var cancelled = new CancellationTokenSource();
        Task<DiagnosticResponse> abandoned = requests.ReadAsync(new DiagnosticQuery("snapshot"), cancelled.Token);
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned);
        requests.Drain(_ => throw new InvalidOperationException("Cancelled work must not capture a snapshot."));
        var pending = Enumerable.Range(0, 16)
            .Select(_ => requests.ReadAsync(new DiagnosticQuery("summary"), CancellationToken.None)).ToArray();
        Assert.Equal(503, (await requests.ReadAsync(new DiagnosticQuery("summary"), CancellationToken.None)).Status);
        requests.Stop();
        foreach (var result in await Task.WhenAll(pending))
        {
            Assert.Equal(503, result.Status);
        }

        Assert.Equal(503, (await requests.ReadAsync(new DiagnosticQuery("summary"), CancellationToken.None)).Status);
    }

    /// <summary>A port conflict reports an unavailable observer without preventing normal game updates.</summary>
    [Fact]
    public async Task PortConflictIsContainedAndCanBeDisabled()
    {
        var requests = new DiagnosticRequestQueue();
        await using var occupied = new DiagnosticsHttpServer(requests, NullLogger.Instance, port: 0);
        await occupied.StartAsync();
        using var service = new GameDiagnosticsService(NullLogger.Instance, new Uri(occupied.Address!).Port);
        service.Update(true, null, 0, false, false);
        await WaitForAsync(() => service.Status == "Unavailable");
        service.Update(false, null, 0, false, false);
        Assert.Equal("Off", service.Status);
        requests.Stop();
    }

    /// <summary>Applies rapid off/on changes without a port race.</summary>
    [Fact]
    public async Task ServiceCanBeDisabledAndReenabledWithoutRestart()
    {
        var state = DiagnosticTestScenario.CreateState();
        using var service = new GameDiagnosticsService(NullLogger.Instance, port: 0);
        service.Update(true, state, 1, true, false);
        await WaitForAsync(() => service.Status == "On");
        using var client = new HttpClient { BaseAddress = new Uri(service.Address!) };
        Task<HttpResponseMessage> response = client.GetAsync("/diagnostics/summary");
        await WaitForAsync(() =>
        {
            service.Update(true, state, 1, true, false);
            return response.IsCompleted;
        });
        using var result = await response;
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        service.Update(false, state, 1, true, false);
        Assert.Equal("Off", service.Status);
        service.Update(true, state, 1, true, false);
        await WaitForAsync(() => service.Status == "On");
        service.Update(false, null, 0, false, false);
        Assert.Equal("Off", service.Status);
    }

    /// <summary>Services a queued HTTP read as the game update loop would, without a graphics device.</summary>
    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path,
        DiagnosticRequestQueue requests, DiagnosticStateReader reader)
    {
        Task<HttpResponseMessage> response = client.GetAsync(path);
        await WaitForAsync(() =>
        {
            requests.Drain(reader.Read);
            return response.IsCompleted;
        });
        return await response;
    }

    /// <summary>Waits a bounded amount of time for asynchronous listener and HTTP work.</summary>
    private static async Task WaitForAsync(Func<bool> completed)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!completed())
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
