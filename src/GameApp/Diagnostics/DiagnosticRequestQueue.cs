/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Threading.Channels;

namespace GameApp.Diagnostics;

/// <summary>Hands bounded read requests to the simulation thread and returns detached results asynchronously.</summary>
internal sealed class DiagnosticRequestQueue
{
    private readonly Channel<PendingRequest> _requests = Channel.CreateBounded<PendingRequest>(
        new BoundedChannelOptions(16) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });

    /// <summary>Queues a read with a finite wait and cancels abandoned work before it reaches the game state.</summary>
    internal async Task<DiagnosticResponse> ReadAsync(DiagnosticQuery query, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<DiagnosticResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var registration = timeout.Token.Register(() => completion.TrySetCanceled(timeout.Token));
        if (!_requests.Writer.TryWrite(new PendingRequest(query, completion)))
        {
            return DiagnosticResponse.Error(503, "The diagnostic service is stopped or its request queue is full.");
        }

        try
        {
            return await completion.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DiagnosticResponse.Error(503, "The simulation did not service the request within five seconds.");
        }
    }

    /// <summary>Executes at most two queued reads per frame on the thread owning the simulation.</summary>
    internal void Drain(Func<DiagnosticQuery, DiagnosticResponse> read)
    {
        for (int count = 0; count < 2 && _requests.Reader.TryRead(out var request); count++)
        {
            if (request.Completion.Task.IsCompleted)
            {
                continue;
            }

            try
            {
                request.Completion.TrySetResult(read(request.Query));
            }
            catch (Exception error) when (Application.RuntimeFailurePolicy.IsRecoverable(error))
            {
                request.Completion.TrySetException(error);
            }
        }
    }

    /// <summary>Rejects new requests and releases all waiting clients without touching simulation state.</summary>
    internal void Stop()
    {
        _requests.Writer.TryComplete();
        while (_requests.Reader.TryRead(out var request))
        {
            request.Completion.TrySetResult(DiagnosticResponse.Error(503, "The diagnostic service has stopped."));
        }
    }

    /// <summary>Associates one immutable query with its asynchronous completion.</summary>
    private sealed record PendingRequest(DiagnosticQuery Query, TaskCompletionSource<DiagnosticResponse> Completion);
}
