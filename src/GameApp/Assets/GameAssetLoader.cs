/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Assets;

/// <summary>
/// Owns the currently loaded runtime asset set and replaces it atomically.
/// </summary>
internal sealed class GameAssetLoader : IDisposable
{
    private readonly ILogger<GameAssetLoader> _logger;
    private readonly object _progressLock = new();
    private CancellationTokenSource? _pendingLoadCancellation;
    private Task<GameAssetData>? _pendingLoad;
    private GameAssetLoadProgress? _progress;

    /// <summary>
    /// Gets the currently loaded asset set, or <see langword="null"/> before the first load.
    /// </summary>
    internal GameAssetSet? Current
    {
        get; private set;
    }

    /// <summary>Gets the latest background-load progress, or nothing while no load runs.</summary>
    internal GameAssetLoadProgress? Progress
    {
        get
        {
            lock (_progressLock)
            {
                return _progress;
            }
        }
    }

    /// <summary>
    /// Raised after a new asset set replaced the previous one.
    /// </summary>
    /// <remarks>
    /// The replacement remains committed when a subscriber throws, and the previous set is still
    /// released before the exception leaves <see cref="Replace"/>.
    /// </remarks>
    internal event Action<GameAssetSet>? Replaced;

    /// <summary>
    /// Creates the loader for the bundled and local maps.
    /// </summary>
    /// <param name="loggerFactory">The factory used to create component loggers.</param>
    internal GameAssetLoader(ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _logger = loggerFactory.CreateLogger<GameAssetLoader>();
    }

    /// <summary>Loads bundled and local maps and sounds in the background.</summary>
    internal void BeginLoad()
    {
        CancelPendingLoad();
        string maps = LocalGameAssetSource.UserMaps;
        var source = new LocalGameAssetSource(maps, _logger);
        var cancellation = new CancellationTokenSource();
        _pendingLoadCancellation = cancellation;
        SetProgress(new GameAssetLoadProgress(0, 1));
        _pendingLoad = Task.Run(() => source.LoadData(cancellation.Token, SetProgress), cancellation.Token);
    }

    /// <summary>
    /// Completes a finished background load by creating its runtime textures.
    /// </summary>
    /// <param name="graphicsDevice">The device the textures are created on.</param>
    /// <returns>Whether a background load was completed and applied.</returns>
    /// <remarks>Call this from the thread owning the graphics device.</remarks>
    internal bool TryCompleteLoad(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        return _pendingLoad is { IsCompleted: true } && CompletePendingLoad(graphicsDevice);
    }

    /// <summary>
    /// Waits for a running background load and creates its runtime textures.
    /// </summary>
    /// <param name="graphicsDevice">The device the textures are created on.</param>
    /// <returns>Whether a background load was completed and applied.</returns>
    /// <remarks>Call this from the thread owning the graphics device.</remarks>
    internal bool WaitForLoad(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        return _pendingLoad is not null && CompletePendingLoad(graphicsDevice);
    }

    /// <summary>
    /// Applies one pending background load, blocking until its converted assets exist.
    /// </summary>
    /// <param name="graphicsDevice">The device the textures are created on.</param>
    /// <returns>Whether the load produced a new asset set.</returns>
    private bool CompletePendingLoad(GraphicsDevice graphicsDevice)
    {
        Task<GameAssetData> pendingLoad = _pendingLoad!;
        try
        {
            GameAssetData data = pendingLoad.GetAwaiter().GetResult();
            Replace(GameAssetSet.Create(graphicsDevice, data, _logger));
            return true;
        }
        finally
        {
            _pendingLoad = null;
            _pendingLoadCancellation?.Dispose();
            _pendingLoadCancellation = null;
            ClearProgress();
        }
    }

    /// <summary>
    /// Aborts a running background load and observes its outcome.
    /// </summary>
    private void CancelPendingLoad()
    {
        Task<GameAssetData>? pendingLoad = _pendingLoad;
        CancellationTokenSource? cancellation = _pendingLoadCancellation;
        _pendingLoad = null;
        _pendingLoadCancellation = null;
        if (pendingLoad is null)
        {
            ClearProgress();
            return;
        }

        cancellation?.Cancel();
        try
        {
            pendingLoad.GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A discarded load only produces data that nothing references any more.
        }
        finally
        {
            cancellation?.Dispose();
            ClearProgress();
        }
    }

    /// <summary>Stores one immutable progress snapshot from a loading thread.</summary>
    private void SetProgress(GameAssetLoadProgress progress)
    {
        lock (_progressLock)
        {
            if (_progress is GameAssetLoadProgress current &&
                current.TotalUnits == progress.TotalUnits &&
                current.CompletedUnits > progress.CompletedUnits)
            {
                return;
            }

            _progress = progress;
        }
    }

    /// <summary>Removes the progress snapshot after loading stopped or completed.</summary>
    private void ClearProgress()
    {
        lock (_progressLock)
        {
            _progress = null;
        }
    }

    /// <summary>
    /// Replaces the currently owned asset set and disposes its predecessor.
    /// </summary>
    /// <param name="replacement">The fully loaded replacement asset set.</param>
    internal void Replace(GameAssetSet replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        if (ReferenceEquals(Current, replacement))
        {
            return;
        }

        GameAssetSet? previous = Current;
        Current = replacement;
        try
        {
            Replaced?.Invoke(replacement);
        }
        finally
        {
            previous?.Dispose();
        }
    }

    /// <summary>
    /// Releases the currently owned asset set.
    /// </summary>
    public void Dispose()
    {
        CancelPendingLoad();
        Current?.Dispose();
        Current = null;
    }
}
