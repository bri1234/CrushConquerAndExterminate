using System.Runtime.CompilerServices;
using GameCoreLib.Actions;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Navigation;
using GameCoreLib.Combat.Destruction;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Parameters needed to resume the active map sprite batch after a model pass.</summary>
internal readonly record struct ModelView(float Zoom, RasterizerState Rasterizer,
    GraphicsQuality Quality = GraphicsQuality.Medium, Color Background = default, TerrainRenderer? Terrain = null);

/// <summary>Projects rigid GLB models onto the same map plane as the sprite renderer.</summary>
internal sealed class ModelRenderer : IDisposable
{
    private readonly ModelCache _cache;
    private readonly GraphicsDevice _device;
    private readonly ModelBatch _batch;
    private readonly RasterizerState _rasterizer = new() { CullMode = CullMode.None, ScissorTestEnable = true };
    private ModelView _view;
    private Rectangle _area;
    private bool _clearDepth;
    private readonly Dictionary<int, Color> _colors = [];
    private readonly Dictionary<Guid, GameEntity> _patients = [];
    private readonly Dictionary<Guid, Vector3> _repairTargets = [];
    private readonly ConditionalWeakTable<MobileEntity, ModelAnimationController> _animations = new();
    private float _seconds;
    private readonly Texture2D _shadow;

    /// <summary>Reads asset paths once per level. Unavailable models use a diagnostic mesh.</summary>
    internal ModelRenderer(GraphicsDevice device)
    {
        _cache = new ModelCache(device, Path.Combine(AppContext.BaseDirectory, "Assets3D"));
        _device = device;
        _batch = new ModelBatch(device);
        _shadow = CreateShadow(device);
    }

    /// <summary>Builds a soft contact shadow once, shared by all ground models.</summary>
    private static Texture2D CreateShadow(GraphicsDevice device)
    {
        const int size = 64;
        var pixels = new Color[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            Vector2 point = (new Vector2(i % size, i / size) + new Vector2(0.5f)) / size * 2 - Vector2.One;
            pixels[i] = Color.Black * (0.55f * Math.Max(0, 1 - point.LengthSquared()));
        }

        var shadow = new Texture2D(device, size, size);
        shadow.SetData(pixels);
        return shadow;
    }

    /// <summary>Resolves units, structures and aircraft wrecks by stable definition.</summary>
    private ModelMesh? Resolve(GameEntity entity)
    {
        int id = entity switch
        {
            MobileEntity unit => unit.DefinitionId,
            StructureEntity building => building.DefinitionId,
            FallingAircraftWreckEntity wreck => wreck.DefinitionId,
            _ => -1,
        };
        return id < 0 ? null : _cache.Resolve(id, entity, _view.Zoom);
    }

    /// <summary>Starts an independent depth range for the ground or aircraft layer.</summary>
    internal void BeginPass(ModelView view, Rectangle area, GameLevel level, TimeSpan? time, bool airborne = false)
    {
        _seconds = (float)(time?.TotalSeconds ?? 0);
        _repairTargets.Clear();
        _patients.Clear();
        _colors.Clear();
        foreach (GamePlayer player in level.Players)
        {
            _colors[player.Id] = PlayerColors.Get(player.ColorIndex);
        }

        _view = view;
        _area = area;
        _clearDepth = true;
        _cache.SetQuality(view.Quality);
        _batch.Begin(view.Zoom, view.Quality, airborne);
    }

    /// <summary>Draws only visible ground casters before the first map layer is submitted.</summary>
    internal void PrepareLighting(ModelView view, Rectangle area, GameLevel level, TimeSpan? time,
        IReadOnlyList<GameEntity> entities)
    {
        BeginPass(view, area, level, time);
        foreach (GameEntity entity in entities)
        {
            if (!EntityRenderer.IsDrawnAboveMap(entity))
            {
                TryQueue(entity, depthOnly: true);
            }
        }

        _batch.PrepareLighting(view.Background);
    }

    /// <summary>Draws contact shadows at ground anchors, including those of airborne units.</summary>
    internal void DrawShadows(SpriteBatch batch, IReadOnlyList<GameEntity> entities)
    {
        foreach (GameEntity entity in entities)
        {
            if (entity is not (MobileEntity or StructureEntity or FallingAircraftWreckEntity))
            {
                continue;
            }

            Vector2 anchor = (entity is MobileEntity mobile
                ? MobileEntityVisualAnchorResolver.ResolveGroundAnchor(mobile).ToVector2()
                : entity.Position.ToVector2()) - _area.Location.ToVector2();
            if (OutsideView(anchor) || Resolve(entity) is not ModelMesh mesh)
            {
                continue;
            }

            if (entity is DamageableEntity patient && patient.HitPoints < patient.MaximumHitPoints)
            {
                _patients[patient.Id] = patient;
            }

            Vector2 extent = mesh.Calibration.ShadowSize;
            Vector2 offset = mesh.Calibration.Offset;
            // This pass visits visible models before either the bay or its vehicle can be drawn.
            if (entity is Vehicle { RepairBayState: RepairBayState.Repairing, RepairBayEntityId: Guid bayId } vehicle)
            {
                _repairTargets[bayId] = WorldPoint(EntityRenderer.GetVisualAnchor(vehicle) + offset) +
                    Vector3.Up * (mesh.Calibration.Top * .85f);
            }

            if (entity is StructureEntity)
            {
                offset.X = 0;
            }

            float strength = .35f + .65f * ConstructionStage.From(entity).HeightFraction;
            strength *= 1 - (DestructionStage.From(entity, mesh.Calibration)?.Progress ?? 0);
            batch.Draw(_shadow, anchor + offset, null, Color.White * strength, 0,
                new Vector2(32), extent / 64, SpriteEffects.None, 0);
        }
    }

    /// <summary>Retains a border for tall structures and overhanging weapons.</summary>
    private bool OutsideView(Vector2 point) =>
        point.X < -256 || point.Y < -256 || point.X > _area.Width + 256 || point.Y > _area.Height + 256;

    /// <summary>Effects and projectile shadows are separate from the owner's model.</summary>
    internal static bool IsModelLayer(GroundRenderItem item) =>
        !item.IsPreview && item.Kind == GroundRenderItemKind.Entity;

    /// <summary>Queues each visible model once, including its animated attachments.</summary>
    internal bool TryQueue(GameEntity entity, bool depthOnly = false, bool preview = false)
    {
        if (entity is TechBunker bunker)
        {
            if (!depthOnly && !OutsideView(bunker.Position.ToVector2() - _area.Location.ToVector2()))
            {
                MapObjects.Bunker(Geometry, bunker, WorldPoint(bunker.Position.ToVector2()));
            }

            return true;
        }

        if (entity is not (MobileEntity or StructureEntity or FallingAircraftWreckEntity))
        {
            return false;
        }

        Vector2 anchor = EntityRenderer.GetVisualAnchor(entity) - _area.Location.ToVector2();
        if (OutsideView(anchor))
        {
            return true;
        }

        if (entity is DamageableEntity { DestructionPhase: DestructionPhase.Complete })
        {
            return true;
        }

        if (Resolve(entity) is not ModelMesh mesh)
        {
            if (!depthOnly)
            {
                MapObjects.Missing(Geometry, WorldPoint(EntityRenderer.GetVisualAnchor(entity)),
                    _colors.GetValueOrDefault(entity.OwnerId));
            }

            return true;
        }

        float yaw = ModelPose.BodyYaw(entity);
        Vector2 center = _device.Viewport.Bounds.Size.ToVector2() / (2 * _view.Zoom);
        Vector3 origin = ModelAlignment.Ground(anchor + mesh.Calibration.Offset - center);
        var destruction = DestructionStage.From(entity, mesh.Calibration);
        ModelAnimationController? animation = null;
        if (entity is MobileEntity unit)
        {
            animation = _animations.GetOrCreateValue(unit);
            animation.Advance(unit, mesh.Calibration.Scale, _seconds);
        }

        Matrix world = Matrix.CreateScale(mesh.Calibration.Scale) * (destruction?.Transform ?? Matrix.Identity);
        if (entity is Aircraft && animation is not null)
        {
            world *= Matrix.CreateRotationZ(animation.Bank);
        }

        world *= Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(origin);
        ConstructionStage stage = ConstructionStage.From(entity);
        float time = entity is Building ? BuildingEffectRenderer.LocalTime(entity.Id, _seconds) : _seconds;
        // The power station's discharge follows the rising half of the coil animation.
        float poseTime = entity is Building { DefinitionId: 84 } ? time : _seconds;
        mesh.Pose.Update(entity, poseTime, animation, preview || destruction.HasValue ? 0 : stage.Motion);
        _batch.Add(mesh, entity, world, _colors.GetValueOrDefault(entity.OwnerId, Color.Transparent),
            depthOnly || destruction.HasValue ? null : animation,
            destruction?.Surface ?? stage.ShaderParameters(mesh, origin), destruction);
        if (destruction is { } death)
        {
            if (!depthOnly && entity is StructureEntity or Vehicle)
            {
                death.AddDust(Geometry, origin, mesh.Calibration, _view.Quality);
            }

            return true;
        }

        if (!depthOnly && !preview && entity is Tower { DefinitionId: 114, IsFiring: true } tower)
        {
            new BuildingEffectRenderer(Geometry, mesh.Pose, world, _seconds, _view.Quality).Charge(tower);
        }

        if (!depthOnly && !preview && entity is Building building)
        {
            Vector3? target = building.IsRepairingVehicle && _repairTargets.TryGetValue(building.Id, out Vector3 point)
                ? point : null;
            var effects = new BuildingEffectRenderer(Geometry, mesh.Pose, world, time, _view.Quality);
            effects.Add(building, target);
        }

        if (!depthOnly && entity is MobileEntity mobile && animation is not null)
        {
            if (mobile.DefinitionId is >= 133 and <= 141)
            {
                PrototypeMount.Add(Geometry, mobile, mesh.Calibration, origin,
                    _colors.GetValueOrDefault(mobile.OwnerId), animation, _seconds);
            }

            if (!preview && PrototypeRepairSystem.IsRepairer(mobile))
            {
                AddRepairArm(mobile, origin, mesh.Calibration.Top);
            }

            if (mobile.IsPreparingSuicide && SuicidePreparationCatalog.TryGet(mobile.DefinitionId, out _, out int ticks))
            {
                float t = mobile.SuicidePreparationElapsedTicks / (float)ticks;
                Vector3 charge = origin + Vector3.Up * (mesh.Calibration.Top * .65f);
                Geometry.Puff(charge, 10 + 26 * t, new Color(255, 65, 12, 0) * (.7f + .3f * MathF.Sin(30 * t)));
                Geometry.Puff(charge, 4 + 8 * t, new Color(255, 215, 83, 0));
            }
        }

        if (!depthOnly && stage.Progress < 1)
        {
            _batch.AddSite(mesh, origin, yaw, stage, _seconds, _view.Quality);
        }

        return true;
    }

    /// <summary>Fold the jointed tool against the body until the patient is in reach.</summary>
    private void AddRepairArm(MobileEntity unit, Vector3 origin, float height)
    {
        Matrix facing = Matrix.CreateRotationY(ModelAlignment.Yaw(unit.BodyAngle));
        Vector3 shoulder = origin + Vector3.Up * height * .78f + facing.Right * 4;
        Vector3 tool = shoulder + facing.Backward * 5 + Vector3.Down * 6;
        bool active = false;
        if (unit.PendingActionKind == UnitActionKind.RepairUnit && unit.TargetEntityId is Guid id &&
            _patients.TryGetValue(id, out GameEntity? patient) && EntityFootprint.AreAdjacent(unit, patient) &&
            TurretController.IsOnTarget(unit, patient.Position))
        {
            Vector3 surface = WorldPoint(EntityRenderer.GetVisualAnchor(patient)) + Vector3.Up * 7;
            tool = Vector3.Lerp(shoulder, surface, .78f) + Vector3.Up * MathF.Sin(_seconds * 13);
            active = true;
        }

        Vector3 elbow = Vector3.Lerp(shoulder, tool, .46f) + Vector3.Up * (active ? 9 : 5);
        Geometry.Beam(shoulder, elbow, 4, new Color(170, 114, 53));
        Geometry.Beam(elbow, tool, 3, new Color(131, 160, 172));
        Geometry.Box(elbow, Vector3.Right * 2, Vector3.Up * 2, Vector3.Backward * 2, Color.DarkSlateGray);
        if (active)
        {
            Geometry.Puff(tool, 5 + 2 * MathF.Sin(53 * _seconds), new Color(57, 210, 255, 0));
            for (int i = 0; i < 5; i++)
            {
                float age = (_seconds * 4 + i * .2f) % 1;
                Vector3 spark = tool + new Vector3(MathF.Sin(i * 5) * 9, 7 - age * 16, MathF.Cos(i * 5) * 7) * age;
                Geometry.Puff(spark, 1.6f, new Color(255, 174, 56, 0) * (1 - age));
            }
        }
    }

    /// <summary>Converts a map location into the current camera's centered model space.</summary>
    internal Vector3 WorldPoint(Vector2 mapPoint) => ModelAlignment.Ground(mapPoint -
        _area.Location.ToVector2() - _device.Viewport.Bounds.Size.ToVector2() / (2 * _view.Zoom));

    internal ModelGeometry Geometry => _batch.Geometry;

    /// <summary>Uses the finished, stationary LOD0 mesh without enrolling it in shadow passes.</summary>
    internal void DrawPreview(SpriteBatch batch, StructureEntity building, bool valid)
    {
        Flush(batch);
        if (TryQueue(building, preview: true))
        {
            Flush(batch, valid);
        }
    }

    /// <summary>Draws a run of models before the next sprite, preserving the map scissor and zoom.</summary>
    internal void Flush(SpriteBatch batch, bool? preview = null)
    {
        if (_batch.IsEmpty)
        {
            return;
        }

        batch.End();
        if (_clearDepth)
        {
            _device.Clear(ClearOptions.DepthBuffer, Color.Transparent, 1, 0);
            _clearDepth = false;
        }

        _device.RasterizerState = _rasterizer;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        _device.SamplerStates[0] = SamplerState.LinearWrap;

        _batch.Flush(preview);
        batch.Begin(samplerState: _view.Terrain is null ? SamplerState.PointClamp : SamplerState.LinearClamp,
            rasterizerState: _view.Rasterizer,
            transformMatrix: Matrix.CreateScale(_view.Zoom));
    }

    /// <summary>Releases the per-level GPU cache.</summary>
    public void Dispose()
    {
        _cache.Dispose();
        _shadow.Dispose();
        _batch.Dispose();
        _rasterizer.Dispose();
    }
}
