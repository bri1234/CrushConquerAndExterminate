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

using GameCoreLib.Entity;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Map;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>
/// Draws calibrated models, projectiles, surface marks and particle effects in map order.
/// </summary>
internal sealed class EntityRenderer : IDisposable
{
    private readonly ModelRenderer _models;
    private Texture2D? _surfaceAtlas;
    private readonly ProjectileRenderer _shots = new();
    private readonly ParticleRenderer _particles = new();
    private readonly StructureDamageEffectRenderer _damageEffects;
    private readonly OilPatchFireRenderer _oilFires;
    private readonly BoltPainter _boltPainter;
    private readonly BeamEffectRenderer _beams;
    private readonly FenceArcRenderer _fenceArcs;
    private readonly WaveEffectRenderer _waves;
    private readonly ShieldDomeRenderer _shieldDomes;

    /// <summary>Prepares high-quality depth maps from the same visibility-filtered list as the color pass.</summary>
    internal void PrepareLighting(GameLevel level, ModelView view,
        IReadOnlyList<GameEntity> entities, Rectangle area, TimeSpan? time)
    {
        _models.PrepareLighting(view, area, level, time, entities);
    }

    /// <summary>
    /// Creates a renderer with per-level model and effect caches.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used for rendering.</param>
    internal EntityRenderer(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _models = new ModelRenderer(graphicsDevice);
        _boltPainter = new BoltPainter(graphicsDevice);
        _beams = new BeamEffectRenderer(_boltPainter);
        _fenceArcs = new FenceArcRenderer(_boltPainter);
        _waves = new WaveEffectRenderer(graphicsDevice);
        _shieldDomes = new ShieldDomeRenderer(graphicsDevice);
        _damageEffects = new StructureDamageEffectRenderer();
        _oilFires = new OilPatchFireRenderer();
    }

    /// <summary>
    /// Draws ground objects in depth order and airborne models above the map overlay.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="level">The level containing players and entities.</param>
    /// <param name="orderedEntities">The visible entities prepared once for this frame's passes.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="animationElapsedTime">
    /// The optional elapsed time used for visual entity animations.
    /// </param>
    /// <param name="visibleEntityIds">
    /// The entity identifiers allowed to be drawn, or <see langword="null"/> to draw all entities.
    /// </param>
    /// <param name="pass">The side of the topmost map layer being drawn.</param>
    /// <param name="buildingPreview">An optional translucent structure placed in the ground order.</param>
    /// <param name="modelView">Orthographic view for this map pass.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        GameLevel level,
        IReadOnlyList<GameEntity> orderedEntities,
        Rectangle visibleWorldArea,
        TimeSpan? animationElapsedTime,
        IReadOnlySet<Guid>? visibleEntityIds,
        EntityRenderPass pass,
        (int DefinitionId, int OwnerId, FixedVector2 Position, bool Valid)? buildingPreview,
        ModelView modelView)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(level);

        ArgumentNullException.ThrowIfNull(orderedEntities);

        _particles.Quality = modelView.Quality;
        _models.BeginPass(modelView, visibleWorldArea, level, animationElapsedTime, pass == EntityRenderPass.Airborne);
        if (pass == EntityRenderPass.Airborne)
        {
            foreach (GameEntity entity in orderedEntities.Where(IsDrawnAboveMap))
            {
                _models.TryQueue(entity);
            }

            _models.Flush(spriteBatch);
            return;
        }

        _models.DrawShadows(spriteBatch, orderedEntities);

        var effects = new List<EntityEffectSprite>();
        effects.AddRange(_damageEffects.Resolve(level, animationElapsedTime));
        effects.AddRange(_oilFires.Resolve(level, animationElapsedTime));
        if (visibleEntityIds is not null)
        {
            effects.RemoveAll(effect => !visibleEntityIds.Contains(effect.Owner.Id));
        }

        StructureEntity? preview = buildingPreview is { } placement
            ? StructureFactory.Create(
                BuildingDefinitionCatalog.Get(placement.DefinitionId),
                placement.Position,
                placement.OwnerId)
            : null;
        foreach (GroundRenderItem item in PrepareGroundItems(orderedEntities, effects, preview))
        {
            modelView.Terrain?.DrawUntil(spriteBatch, item.Depth, _models);
            if (item.IsPreview)
            {
                _models.DrawPreview(spriteBatch, (StructureEntity)item.Owner, buildingPreview!.Value.Valid);
                continue;
            }

            if (ModelRenderer.IsModelLayer(item) && _models.TryQueue(item.Owner))
            {
                continue;
            }

            _models.Flush(spriteBatch);
            if (item.Effect is { } effect)
            {
                _particles.DrawLoop(spriteBatch, effect, visibleWorldArea, animationElapsedTime);
                continue;
            }

            if (item.Owner is Projectile projectile)
            {
                _shots.Draw(spriteBatch, projectile, visibleWorldArea, _models, _particles.Quality,
                    item.Kind == GroundRenderItemKind.ProjectileShadow);
                continue;
            }

            if (item.Owner is VisualEffectEntity { Tracer: { } trace } hit &&
                (visibleEntityIds is null || visibleEntityIds.Contains(trace.Shooter)))
            {
                _shots.DrawTracer(spriteBatch, hit, visibleWorldArea);
            }

            if (item.Owner is VisualEffectEntity burst)
            {
                _particles.TryDraw(spriteBatch, burst, visibleWorldArea);
            }
            else if (item.Owner is OilPatch or GroundDecalEntity)
            {
                _surfaceAtlas ??= SurfaceAtlas.Create(spriteBatch.GraphicsDevice);
                MapObjects.Surface(spriteBatch, _surfaceAtlas, item.Owner,
                    item.Owner.Position.ToVector2() - visibleWorldArea.Location.ToVector2(),
                    (float)animationElapsedTime.GetValueOrDefault().TotalSeconds);
            }
        }

        _models.Flush(spriteBatch);

        // The shield dome covers what it protects, so it goes over the ground entities inside
        // it and under everything that flies above it.
        _shieldDomes.Draw(spriteBatch, orderedEntities, visibleWorldArea);

        _waves.Draw(
            spriteBatch,
            orderedEntities.OfType<WaveEffectEntity>(),
            visibleWorldArea);

        // Beam bolts and fence arcs are drawn last: they have no sprite to sort with, and a
        // bolt that disappeared behind the unit it just hit would be hard to read.
        _beams.Draw(
            spriteBatch,
            orderedEntities.OfType<BeamEffectEntity>(),
            visibleWorldArea);

        _fenceArcs.Draw(
            spriteBatch,
            level.Map,
            orderedEntities.OfType<Fence>(),
            visibleWorldArea,
            animationElapsedTime);
    }

    /// <summary>Builds the depth-sorted operations for one ground pass.</summary>
    /// <param name="entities">Visible entities prepared for the current frame.</param>
    /// <param name="effects">Visible damage and oil-fire sprites.</param>
    /// <param name="preview">An optional placement preview.</param>
    /// <returns>Ground operations from back to front.</returns>
    internal static IReadOnlyList<GroundRenderItem> PrepareGroundItems(
        IReadOnlyList<GameEntity> entities,
        IReadOnlyList<EntityEffectSprite> effects,
        StructureEntity? preview = null)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(effects);
        var items = new List<GroundRenderItem>();

        foreach (GameEntity entity in entities)
        {
            int depth = GetRenderGroup(entity) switch
            {
                0 => int.MinValue,
                1 => int.MinValue + 1,
                _ => GetRenderDepth(entity),
            };
            if (entity is Projectile { HeightInPixels: > 0 })
            {
                items.Add(new GroundRenderItem(entity, GroundRenderItemKind.ProjectileShadow,
                    depth - 1, 0, 0));
            }

            if (IsDrawnAboveMap(entity) || !IsDrawnWithGroundEntities(entity))
            {
                continue;
            }

            items.Add(new GroundRenderItem(entity, GroundRenderItemKind.Entity, depth,
                entity is StructureEntity ? 1 : 2, 0));
        }

        if (preview is not null)
        {
            items.Add(new GroundRenderItem(preview, GroundRenderItemKind.Entity,
                GetRenderDepth(preview), 1, 0, IsPreview: true));
        }

        for (int index = 0; index < effects.Count; index++)
        {
            EntityEffectSprite effect = effects[index];
            int depth = checked((int)MathF.Floor(effect.WorldPosition.Y + effect.HeightInPixels));
            items.Add(new GroundRenderItem(effect.Owner, GroundRenderItemKind.Effect,
                depth, 3, index, Effect: effect));
        }

        return items
            .OrderBy(item => item.Depth)
            .ThenBy(item => item.TieOrder)
            .ThenBy(item => item.IsPreview ? Guid.Empty : item.Owner.Id)
            .ThenBy(item => item.Sequence)
            .ToArray();
    }

    /// <summary>
    /// Filters and sorts the entities shared by the ground, shadow, and airborne passes of one frame.
    /// </summary>
    /// <param name="entities">The current map entities.</param>
    /// <param name="visibleEntityIds">The identifiers allowed to be drawn, or null to draw all.</param>
    /// <returns>The ordered visible entities, including aircraft needed for ground-pass shadows.</returns>
    /// <remarks>Prepare again for every frame; do not retain this list across simulation or visibility changes.</remarks>
    internal static IReadOnlyList<GameEntity> PrepareEntities(
        IEnumerable<GameEntity> entities,
        IReadOnlySet<Guid>? visibleEntityIds)
    {
        ArgumentNullException.ThrowIfNull(entities);
        IEnumerable<GameEntity> visibleEntities = entities
            .Where(entity => entity is not MobileEntity { IsLoaded: true });
        if (visibleEntityIds is not null)
        {
            visibleEntities = visibleEntities.Where(entity => visibleEntityIds.Contains(entity.Id));
        }

        return OrderEntities(visibleEntities);
    }

    /// <summary>
    /// Gets whether one entity belongs to the depth-sorted ground pass.
    /// </summary>
    /// <param name="entity">The entity to classify.</param>
    /// <returns>Whether the entity is drawn with the ground entities.</returns>
    /// <remarks>
    /// Beams and waves are overlays. Aircraft shadows share the model contact shadow pass.
    /// </remarks>
    private static bool IsDrawnWithGroundEntities(GameEntity entity) =>
        entity is not BeamEffectEntity and not WaveEffectEntity;

    /// <summary>
    /// Gets whether one entity is in the air and belongs above the topmost map layer.
    /// </summary>
    /// <param name="entity">The entity to classify.</param>
    /// <returns>Whether the entity is drawn after the second map layer.</returns>
    /// <remarks>
    /// An aircraft can enter its takeoff state while its height is still zero, so its render
    /// pass follows its actual height rather than its ground occupancy state.
    /// The shadow of an aircraft stays with the ground pass: it falls onto the landscape and
    /// belongs under whatever the topmost layer draws over it. A wreck that has come down is
    /// on the map again and burns out there.
    /// </remarks>
    internal static bool IsDrawnAboveMap(GameEntity entity) => entity switch
    {
        Aircraft aircraft => aircraft.Height > Fixed64.Zero,
        FallingAircraftWreckEntity wreck => !wreck.HasLanded,
        _ => false,
    };

    /// <summary>
    /// Orders entities by their ground anchors, with flat ground marks and oil below the models.
    /// </summary>
    /// <param name="entities">The entities to order.</param>
    /// <returns>The entities in back-to-front rendering order.</returns>
    internal static IReadOnlyList<GameEntity> OrderEntities(IEnumerable<GameEntity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        return entities
            .OrderBy(GetRenderGroup)
            .ThenBy(GetRenderDepth)
            .ThenBy(entity => entity.Id)
            .ToArray();
    }

    /// <summary>
    /// Gets the pixel depth of an entity's ground anchor.
    /// </summary>
    /// <param name="entity">The entity being ordered.</param>
    /// <returns>Vertical ground position rounded down to a whole pixel.</returns>
    private static int GetRenderDepth(GameEntity entity)
    {
        Fixed64 y = entity is MobileEntity mobile
            ? MobileEntityVisualAnchorResolver.ResolveGroundAnchor(mobile).Y
            : entity.Position.Y;
        return checked((int)(y.RawValue >> Fixed64.FractionalBits));
    }

    /// <summary>
    /// Keeps ground marks and flat oil sources below the depth-sorted models.
    /// </summary>
    /// <param name="entity">The entity whose group is requested.</param>
    /// <returns>The ground group of the entity.</returns>
    private static int GetRenderGroup(GameEntity entity) => entity switch
    {
        GroundDecalEntity => 0,
        OilPatch => 1,
        _ => 2,
    };

    /// <summary>
    /// Draws a translucent completed building without adding it to simulation state.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="level">The level providing player colors.</param>
    /// <param name="definitionId">The building definition to preview.</param>
    /// <param name="ownerId">The prospective building owner.</param>
    /// <param name="position">The prospective world position.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="animationElapsedTime">The optional elapsed visual animation time.</param>
    /// <param name="view">The map camera used to align the preview.</param>
    internal void DrawBuildingPreview(
        SpriteBatch spriteBatch,
        GameLevel level,
        int definitionId,
        int ownerId,
        FixedVector2 position,
        Rectangle visibleWorldArea,
        TimeSpan? animationElapsedTime,
        ModelView view)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(level);
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        StructureEntity preview = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            position,
            ownerId);
        _models.BeginPass(view, visibleWorldArea, level, animationElapsedTime);
        _models.DrawPreview(spriteBatch, preview, true);
    }

    /// <summary>
    /// Releases model and effect resources.
    /// </summary>
    public void Dispose()
    {
        _models.Dispose();
        _surfaceAtlas?.Dispose();
        _shots.Dispose();
        _particles.Dispose();
        _boltPainter.Dispose();
        _waves.Dispose();
        _shieldDomes.Dispose();
    }

    /// <summary>
    /// Centers mobile units on their navigation footprint and lifts anything that flies.
    /// </summary>
    /// <param name="entity">The entity whose visual anchor is requested.</param>
    /// <returns>The frame origin position in world coordinates.</returns>
    internal static Vector2 GetVisualAnchor(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return entity switch
        {
            MobileEntity mobileEntity =>
                MobileEntityVisualAnchorResolver.Resolve(mobileEntity).ToVector2(),

            // A lobbed shell rises above the ground and comes back down onto its impact point.
            Projectile { HeightInPixels: > 0 } projectile =>
                projectile.Position.ToVector2() - new Vector2(0, ProjectileRenderer.VisualHeight(projectile)),

            FallingAircraftWreckEntity wreck =>
                wreck.Position.ToVector2() - new Vector2(0, wreck.HeightInPixels),

            VisualEffectEntity effect =>
                effect.Position.ToVector2() - new Vector2(0, effect.HeightInPixels),

            _ => entity.Position.ToVector2(),
        };
    }

    /// <summary>Resolves the weapon's additive flight mode for the primary projectile sprite.</summary>
    /// <param name="entity">The entity whose primary sprite is being drawn.</param>
    /// <returns>Whether to use additive blending for the projectile.</returns>
    internal static bool UsesAdditiveFlightSprite(GameEntity entity)
    {
        return entity is Projectile projectile &&
            WeaponCatalog.TryGet(projectile.WeaponId, out WeaponDefinition? weapon) &&
            weapon.Flags.HasFlag(WeaponFlags.AdditiveFlightSprite);
    }
}
