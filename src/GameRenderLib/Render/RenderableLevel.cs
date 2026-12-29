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

using Microsoft.Xna.Framework.Graphics;
using GameCoreLib.Map;
using GameCoreLib.Entity;

namespace GameCoreLib.Render;

/// <summary>
/// Combines a game level with the resources required to render its map.
/// </summary>
public sealed class RenderableLevel : IDisposable
{
    private readonly TileRenderer _tileRenderer;
    private readonly Texture2D? _ownedTileset;
    private EntityRenderer? _entityRenderer;

    /// <summary>Gets the landscape to use when the player selects the map's own artwork.</summary>
    internal TerrainStyle DefaultStyle { get; set; } = TerrainStyle.MapArtwork;

    /// <summary>Allows a player-selected terrain to override the bundled map theme.</summary>
    internal TerrainStyle ResolveStyle(TerrainStyle style) =>
        style == TerrainStyle.MapArtwork ? DefaultStyle : style;

    /// <summary>Gets or sets the map camera and graphics quality.</summary>
    internal ModelView ModelView { get; set; } = new(1, RasterizerState.CullNone);

    /// <summary>Creates GPU resources lazily so map validation and minimaps remain inexpensive.</summary>
    private EntityRenderer Entities => _entityRenderer ??= new EntityRenderer(Tileset.GraphicsDevice);

    /// <summary>
    /// Gets the loaded level data.
    /// </summary>
    public GameLevel Level
    {
        get;
    }

    /// <summary>
    /// Gets the texture atlas containing the terrain and overlay tiles.
    /// Its ownership follows this renderable level and it must not be disposed separately.
    /// </summary>
    public Texture2D Tileset
    {
        get;
    }

    /// <summary>
    /// Creates a renderable level from level data and its tileset texture.
    /// The caller retains ownership of the texture.
    /// </summary>
    /// <param name="level">The level to render.</param>
    /// <param name="tileset">The texture containing the map tiles.</param>
    public RenderableLevel(GameLevel level, Texture2D tileset)
        : this(level, tileset, ownsTileset: false)
    {
    }

    /// <summary>
    /// Creates a renderable level and optionally takes ownership of its tileset.
    /// </summary>
    /// <param name="level">The level to render.</param>
    /// <param name="tileset">The texture containing the map tiles.</param>
    /// <param name="ownsTileset">Whether this instance disposes the tileset.</param>
    /// <param name="sourceSize">Atlas pixels per side of one logical map cell.</param>
    internal RenderableLevel(GameLevel level, Texture2D tileset, bool ownsTileset, int sourceSize = MapTile.WidthInPixels)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(tileset);

        Level = level;
        Tileset = tileset;
        _tileRenderer = new TileRenderer(tileset, sourceSize);
        _ownedTileset = ownsTileset ? tileset : null;
    }

    /// <summary>
    /// Draws the part of the map covered by the visible world area.
    /// The terrain layer is drawn first, then the entities standing on the map, then the
    /// overlay layer, so that they appear behind the topmost map layer. Aircraft in the air
    /// follow last and are drawn over both map layers.
    /// The sprite batch must already be active.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="drawTerrainLayer">Whether terrain tiles are drawn.</param>
    /// <param name="drawOverlayLayer">Whether overlay tiles are drawn.</param>
    /// <param name="drawEntities">Whether gameplay entities are drawn.</param>
    /// <param name="visibleEntityIds">
    /// The entity identifiers allowed to be drawn, or <see langword="null"/> to draw all entities.
    /// </param>
    /// <param name="animationElapsedTime">
    /// The optional elapsed time used for visual entity animations.
    /// </param>
    /// <param name="drawAirborneEntities">
    /// Whether aircraft in the air are drawn, or <see langword="null"/> to follow
    /// <paramref name="drawEntities"/>. A caller that draws the two map layers in separate
    /// calls uses this to keep the airborne pass with the layer it belongs over.
    /// </param>
    public void Draw(
        SpriteBatch spriteBatch,
        Rectangle visibleWorldArea,
        bool drawTerrainLayer = true,
        bool drawOverlayLayer = true,
        bool drawEntities = true,
        TimeSpan? animationElapsedTime = null,
        IReadOnlySet<Guid>? visibleEntityIds = null,
        bool? drawAirborneEntities = null)
    {
        IReadOnlyList<GameEntity> orderedEntities = drawEntities || (drawAirborneEntities ?? drawEntities)
            ? EntityRenderer.PrepareEntities(Level.Map.Entities, visibleEntityIds)
            : Array.Empty<GameEntity>();
        DrawPrepared(
            spriteBatch, visibleWorldArea, orderedEntities,
            drawTerrainLayer, drawOverlayLayer, drawEntities,
            animationElapsedTime, visibleEntityIds, drawAirborneEntities);
    }

    /// <summary>Draws map layers using the same ordered entity list for all passes of one frame.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="orderedEntities">The list prepared from this map and visibility set for this frame.</param>
    /// <param name="drawTerrainLayer">Whether terrain tiles are drawn.</param>
    /// <param name="drawOverlayLayer">Whether overlay tiles are drawn.</param>
    /// <param name="drawEntities">Whether ground entities and shadows are drawn.</param>
    /// <param name="animationElapsedTime">The optional elapsed visual animation time.</param>
    /// <param name="visibleEntityIds">The same visibility set used to prepare the list, or null for all.</param>
    /// <param name="drawAirborneEntities">Whether airborne entities are drawn, or null to follow ground entities.</param>
    /// <param name="buildingPreview">An optional placement preview drawn with the ground entities.</param>
    /// <remarks>The caller retains the prepared entity list only for this frame.</remarks>
    internal void DrawPrepared(
        SpriteBatch spriteBatch,
        Rectangle visibleWorldArea,
        IReadOnlyList<GameEntity> orderedEntities,
        bool drawTerrainLayer = true,
        bool drawOverlayLayer = true,
        bool drawEntities = true,
        TimeSpan? animationElapsedTime = null,
        IReadOnlySet<Guid>? visibleEntityIds = null,
        bool? drawAirborneEntities = null,
        (int DefinitionId, int OwnerId, FixedVector2 Position, bool Valid)? buildingPreview = null)
    {
        ArgumentNullException.ThrowIfNull(orderedEntities);
        // The depth targets must be complete before submitting terrain to the current framebuffer.
        if (drawTerrainLayer && drawEntities && ModelView is { Quality: GraphicsQuality.High } view)
        {
            Entities.PrepareLighting(Level, view, orderedEntities,
                visibleWorldArea, animationElapsedTime);
        }

        if (ModelView.Terrain is { } terrain)
        {
            terrain.Begin(spriteBatch, Level.Map, visibleWorldArea, ModelView, animationElapsedTime,
                drawTerrainLayer, drawOverlayLayer);
        }
        else if (drawTerrainLayer)
        {
            _tileRenderer.Draw(
                spriteBatch,
                Level.Map,
                visibleWorldArea,
                drawTerrainLayer: true,
                drawOverlayLayer: false);
        }

        if (drawEntities)
        {
            DrawEntityPass(
                spriteBatch,
                visibleWorldArea,
                orderedEntities,
                animationElapsedTime,
                visibleEntityIds,
                EntityRenderPass.Ground,
                buildingPreview);
        }

        if (ModelView.Terrain is { } landscape)
        {
            landscape.DrawUntil(spriteBatch, int.MaxValue);
        }
        else if (drawOverlayLayer)
        {
            _tileRenderer.Draw(
                spriteBatch,
                Level.Map,
                visibleWorldArea,
                drawTerrainLayer: false,
                drawOverlayLayer: true);
        }

        if (drawAirborneEntities ?? drawEntities)
        {
            DrawEntityPass(
                spriteBatch,
                visibleWorldArea,
                orderedEntities,
                animationElapsedTime,
                visibleEntityIds,
                EntityRenderPass.Airborne);
        }
    }

    /// <summary>
    /// Draws one entity pass, if the level has any entities to draw at all.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="orderedEntities">The ordered visible entities shared by this frame's passes.</param>
    /// <param name="animationElapsedTime">The optional elapsed visual animation time.</param>
    /// <param name="visibleEntityIds">The identifiers allowed to be drawn, or null for all.</param>
    /// <param name="pass">The side of the topmost map layer being drawn.</param>
    /// <param name="buildingPreview">An optional placement preview for the ground pass.</param>
    private void DrawEntityPass(
        SpriteBatch spriteBatch,
        Rectangle visibleWorldArea,
        IReadOnlyList<GameEntity> orderedEntities,
        TimeSpan? animationElapsedTime,
        IReadOnlySet<Guid>? visibleEntityIds,
        EntityRenderPass pass,
        (int DefinitionId, int OwnerId, FixedVector2 Position, bool Valid)? buildingPreview = null)
    {
        if (Level.Map.Entities.Count == 0 && buildingPreview is null)
        {
            return;
        }

        Entities.Draw(
            spriteBatch,
            Level,
            orderedEntities,
            visibleWorldArea,
            animationElapsedTime,
            visibleEntityIds,
            pass,
            buildingPreview,
            ModelView);
    }

    /// <summary>
    /// Draws a translucent building preview without changing the map entity collection.
    /// The sprite batch must already be active.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="definitionId">The building definition to preview.</param>
    /// <param name="ownerId">The prospective building owner.</param>
    /// <param name="position">The tile-snapped prospective world position.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="animationElapsedTime">The optional elapsed visual animation time.</param>
    public void DrawBuildingPreview(
        SpriteBatch spriteBatch,
        int definitionId,
        int ownerId,
        FixedVector2 position,
        Rectangle visibleWorldArea,
        TimeSpan? animationElapsedTime = null)
    {
        Entities.DrawBuildingPreview(
            spriteBatch,
            Level,
            definitionId,
            ownerId,
            position,
            visibleWorldArea,
            animationElapsedTime, ModelView);
    }

    /// <summary>
    /// Releases the tileset when it is owned by this instance.
    /// </summary>
    public void Dispose()
    {
        _entityRenderer?.Dispose();
        _ownedTileset?.Dispose();
    }
}
