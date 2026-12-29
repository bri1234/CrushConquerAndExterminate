/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Multiplayer;
using Microsoft.Extensions.Logging;

namespace GameApp.Diagnostics;

/// <summary>Applies the persistent diagnostic option and services reads between game updates.</summary>
internal sealed class GameDiagnosticsService : IDisposable
{
    private readonly ILogger _logger;
    private readonly int _port;
    private readonly DiagnosticStateReader _reader = new();
    private DiagnosticRequestQueue? _requests;
    private DiagnosticsHttpServer? _server;
    private Task _lifecycle = Task.CompletedTask;
    private bool _enabled;
    private string _status = "Off";

    /// <summary>Gets the current listener status for the settings dialog.</summary>
    internal string Status => Volatile.Read(ref _status);

    /// <summary>Gets the active loopback address after the listener has started.</summary>
    internal string? Address => _server?.Address;

    /// <summary>Creates the application-owned diagnostic lifecycle.</summary>
    internal GameDiagnosticsService(ILogger logger, int port = DiagnosticsHttpServer.DefaultPort)
    {
        _logger = logger;
        _port = port;
    }

    /// <summary>Applies option changes and executes queued reads on the calling simulation thread.</summary>
    internal void Update(bool enabled, LockstepGameState? state, int localPlayerId, bool isHost, bool isPaused)
    {
        if (enabled != _enabled)
        {
            _enabled = enabled;
            _requests?.Stop();
            _reader.Dispose();
            var previous = _server;
            _requests = enabled ? new DiagnosticRequestQueue() : null;
            _server = _requests is null ? null : new DiagnosticsHttpServer(_requests, _logger, _port);
            Volatile.Write(ref _status, enabled ? "Starting" : "Off");
            Task pending = _lifecycle;
            var next = _server;
            _lifecycle = Task.Run(() => ChangeListenerAsync(pending, previous, next));
        }
        if (_requests is null)
        {
            return;
        }

        _reader.Update(state, localPlayerId, isHost, isPaused);
        _requests.Drain(_reader.Read);
    }

    /// <summary>Serializes listener transitions outside the simulation thread, including rapid option changes.</summary>
    private async Task ChangeListenerAsync(Task pending, DiagnosticsHttpServer? previous, DiagnosticsHttpServer? next)
    {
        await pending.ConfigureAwait(false);
        try
        {
            if (previous is not null)
            {
                await previous.DisposeAsync().ConfigureAwait(false);
            }

            if (next is not null)
            {
                await next.StartAsync().ConfigureAwait(false);
                if (ReferenceEquals(_server, next))
                {
                    Volatile.Write(ref _status, "On");
                }
            }
        }
        catch (Exception error) when (Application.RuntimeFailurePolicy.IsRecoverable(error))
        {
            if (ReferenceEquals(_server, next))
            {
                Volatile.Write(ref _status, "Unavailable");
            }

            _logger.LogWarning(error, "Could not change HTTP diagnostics listener on port {Port}", _port);
        }
    }

    /// <summary>Releases the retained match and waits for listener cleanup when the application exits.</summary>
    public void Dispose()
    {
        _requests?.Stop();
        _reader.Dispose();
        _lifecycle.GetAwaiter().GetResult();
        if (_server is not null)
        {
            _server.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        _server = null;
        _requests = null;
    }
}
