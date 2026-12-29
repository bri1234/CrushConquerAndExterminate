/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Draws one tile-resolution texture that hides unexplored terrain and dims stale sight.
/// </summary>
internal sealed class FogOfWarRenderer : IDisposable
{
    private static readonly Color ExploredTint = new(0, 0, 0, 104);
    private static readonly Color UnexploredTint = Color.Black;
    private readonly GraphicsDevice _graphicsDevice;
    private Texture2D? _texture;
    private Color[] _pixels = [];
    private FogOfWarState? _cachedState;
    private int _cachedTick = -1;
    private int _cachedPlayerId;

    /// <summary>
    /// Creates a fog renderer using the active graphics device.
    /// </summary>
    /// <param name="graphicsDevice">The device used to own the fog texture.</param>
    internal FogOfWarRenderer(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _graphicsDevice = graphicsDevice;
    }

    /// <summary>
    /// Draws fog above the complete world using the active world-space sprite batch.
    /// </summary>
    /// <param name="spriteBatch">The active linearly sampled sprite batch.</param>
    /// <param name="state">The current deterministic game state.</param>
    /// <param name="playerId">The observing local player.</param>
    /// <param name="visibleWorldArea">The camera rectangle in world pixels.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        LockstepGameState state,
        int playerId,
        Rectangle visibleWorldArea)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(state);
        if (state.FogOfWar.Mode == MultiplayerFogOfWarMode.Off)
        {
            return;
        }

        UpdateTexture(state, playerId);
        spriteBatch.Draw(
            _texture!,
            new Rectangle(
                -visibleWorldArea.X,
                -visibleWorldArea.Y,
                checked(state.Map.WidthInTiles * MapTile.WidthInPixels),
                checked(state.Map.HeightInTiles * MapTile.HeightInPixels)),
            Color.White);
    }

    /// <summary>
    /// Draws fog over a scaled-down copy of one world area, such as the minimap.
    /// </summary>
    /// <param name="spriteBatch">The active screen-space sprite batch.</param>
    /// <param name="state">The current deterministic game state.</param>
    /// <param name="playerId">The observing local player.</param>
    /// <param name="destination">The screen rectangle the world area is drawn in.</param>
    /// <param name="sourceWorldArea">The world rectangle the destination shows.</param>
    /// <remarks>
    /// The fog texture holds one texel per map tile, so any view of the world can reuse it by
    /// naming the tiles it covers. That is what keeps the minimap from building and uploading
    /// a second copy of the same visibility every frame.
    /// </remarks>
    internal void DrawScaled(
        SpriteBatch spriteBatch,
        LockstepGameState state,
        int playerId,
        Rectangle destination,
        Rectangle sourceWorldArea)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(state);
        if (state.FogOfWar.Mode == MultiplayerFogOfWarMode.Off)
        {
            return;
        }

        UpdateTexture(state, playerId);
        spriteBatch.Draw(
            _texture!,
            destination,
            new Rectangle(
                sourceWorldArea.X / MapTile.WidthInPixels,
                sourceWorldArea.Y / MapTile.HeightInPixels,
                sourceWorldArea.Width / MapTile.WidthInPixels,
                sourceWorldArea.Height / MapTile.HeightInPixels),
            Color.White);
    }

    /// <summary>
    /// Uploads one texel per map tile when deterministic visibility changes.
    /// </summary>
    /// <param name="state">The current game state.</param>
    /// <param name="playerId">The observing player.</param>
    private void UpdateTexture(LockstepGameState state, int playerId)
    {
        FogOfWarState fog = state.FogOfWar;
        if (ReferenceEquals(_cachedState, fog) &&
            _cachedTick == state.CurrentTick &&
            _cachedPlayerId == playerId)
        {
            return;
        }

        EnsureTexture(fog.WidthInTiles, fog.HeightInTiles);
        int index = 0;
        for (int row = 0; row < fog.HeightInTiles; row++)
        {
            for (int column = 0; column < fog.WidthInTiles; column++)
            {
                _pixels[index++] = GetFogColor(
                    fog.Mode,
                    fog.GetTileState(playerId, column, row));
            }
        }

        _texture!.SetData(_pixels);
        _cachedState = fog;
        _cachedTick = state.CurrentTick;
        _cachedPlayerId = playerId;
    }

    /// <summary>
    /// Creates or resizes the reusable tile-resolution texture and CPU buffer.
    /// </summary>
    /// <param name="width">The map width in tiles.</param>
    /// <param name="height">The map height in tiles.</param>
    private void EnsureTexture(int width, int height)
    {
        if (_texture?.Width == width && _texture.Height == height)
        {
            return;
        }

        _texture?.Dispose();

        // DesktopGL can retain a mipmap filter after model rendering. An incomplete texture samples as opaque black.
        _texture = new Texture2D(_graphicsDevice, width, height, true, SurfaceFormat.Color);
        _pixels = new Color[checked(width * height)];
    }

    /// <summary>
    /// Converts a deterministic tile state into its overlay texel.
    /// </summary>
    /// <param name="mode">The selected fog rule.</param>
    /// <param name="state">The tile state.</param>
    /// <returns>The tile overlay color.</returns>
    private static Color GetFogColor(
        MultiplayerFogOfWarMode mode,
        FogOfWarTileState state) => state switch
        {
            FogOfWarTileState.Unexplored => UnexploredTint,
            FogOfWarTileState.Explored when mode == MultiplayerFogOfWarMode.LineOfSight => ExploredTint,
            FogOfWarTileState.Explored or FogOfWarTileState.Visible => Color.Transparent,
            _ => throw new ArgumentOutOfRangeException(nameof(state)),
        };

    /// <summary>Releases the owned fog texture.</summary>
    public void Dispose() => _texture?.Dispose();
}
