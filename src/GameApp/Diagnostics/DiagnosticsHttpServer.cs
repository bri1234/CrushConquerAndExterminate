/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GameApp.Diagnostics;

/// <summary>Hosts a read-only JSON endpoint on IPv4 loopback without accessing live game objects.</summary>
internal sealed class DiagnosticsHttpServer : IAsyncDisposable
{
    internal const int DefaultPort = 18765;
    private readonly DiagnosticRequestQueue _requests;
    private readonly ILogger _logger;
    private readonly int _port;
    private WebApplication? _application;

    /// <summary>Gets the bound address after startup, including a dynamically assigned test port.</summary>
    internal string? Address => _application?.Urls.SingleOrDefault();

    /// <summary>Creates a server for a bounded simulation request queue.</summary>
    internal DiagnosticsHttpServer(DiagnosticRequestQueue requests, ILogger logger, int port = DefaultPort)
    {
        _requests = requests;
        _logger = logger;
        _port = port;
    }

    /// <summary>Starts Kestrel on loopback; bind failures are reported to the lifecycle owner.</summary>
    internal async Task StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = [],
            ApplicationName = typeof(DiagnosticsHttpServer).Assembly.FullName,
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Listen(IPAddress.Loopback, _port);
            options.Limits.MaxRequestBodySize = 0;
        });
        _application = builder.Build();
        _application.Run(HandleAsync);
        await _application.StartAsync().ConfigureAwait(false);
        _logger.LogInformation("HTTP diagnostics listening at {Address}/diagnostics/summary", Address);
    }

    /// <summary>Validates requests, awaits a detached simulation response, and serializes it off-thread.</summary>
    private async Task HandleAsync(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        try
        {
            DiagnosticResponse response;
            string host = context.Request.Host.Host;
            if (host != "127.0.0.1" && !string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                response = DiagnosticResponse.Error(400, "Use the loopback address or localhost.");
            }
            else if (!HttpMethods.IsGet(context.Request.Method))
            {
                context.Response.Headers.Allow = "GET";
                response = DiagnosticResponse.Error(405, "Only GET requests are supported.");
            }
            else
            {
                var (query, error) = Parse(context.Request);
                response = error ?? await _requests.ReadAsync(query!, context.RequestAborted).ConfigureAwait(false);
            }
            // Serialize before starting the response so serialization failures still yield valid JSON errors.
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(response.Data, DiagnosticJson.Options);
            context.Response.StatusCode = response.Status;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.Body.WriteAsync(json, context.RequestAborted).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
        catch (Exception error) when (Application.RuntimeFailurePolicy.IsRecoverable(error))
        {
            _logger.LogWarning(error, "HTTP diagnostic request failed");
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = 500;
                await context.Response.WriteAsJsonAsync(new
                {
                    Error = "Could not capture diagnostics. See the application log."
                },
                    context.RequestAborted).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Parses bounded query parameters without exposing a command or mutation endpoint.</summary>
    private static (DiagnosticQuery? Query, DiagnosticResponse? Error) Parse(HttpRequest request)
    {
        string path = request.Path.Value?.TrimEnd('/') ?? "";
        string kind;
        Guid? entityId = null;
        switch (path)
        {
            case "/diagnostics/summary":
                kind = "summary";
                break;
            case "/diagnostics/snapshot":
                kind = "snapshot";
                break;
            default:
                if (!path.StartsWith("/diagnostics/entities/", StringComparison.Ordinal))
                {
                    return (null, DiagnosticResponse.Error(404, "Unknown diagnostic endpoint."));
                }

                if (!Guid.TryParse(path["/diagnostics/entities/".Length..], out var id))
                {
                    return (null, DiagnosticResponse.Error(400, "Entity identifiers must be UUIDs."));
                }

                entityId = id;
                kind = "entity";
                break;
        }
        int? playerId = null;
        if (request.Query.TryGetValue("playerId", out var player))
        {
            if (!int.TryParse(player, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < 1)
            {
                return (null, DiagnosticResponse.Error(400, "playerId must be a positive integer."));
            }

            playerId = value;
        }
        string perspective = request.Query["perspective"].ToString();
        if (perspective is not ("" or "player" or "omniscient"))
        {
            return (null, DiagnosticResponse.Error(400, "perspective must be player or omniscient."));
        }

        Guid? matchId = null;
        if (request.Query.TryGetValue("matchId", out var match))
        {
            if (!Guid.TryParse(match, out var parsed))
            {
                return (null, DiagnosticResponse.Error(400, "matchId must be a UUID."));
            }

            matchId = parsed;
        }
        return (new DiagnosticQuery(kind, playerId, perspective == "omniscient", entityId, matchId), null);
    }

    /// <summary>Stops accepting requests and releases the listener with a bounded graceful shutdown.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_application is null)
        {
            return;
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await _application.StopAsync(timeout.Token).ConfigureAwait(false);
        }
        finally
        {
            await _application.DisposeAsync().ConfigureAwait(false);
            _application = null;
        }
    }
}
