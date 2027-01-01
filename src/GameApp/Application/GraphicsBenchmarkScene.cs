using GameCoreLib;
using GameCoreLib.Buildings;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Application;

/// <summary>Renders the same convoy and combat effects at each quality without running a match.</summary>
internal sealed class GraphicsBenchmarkScene : IDisposable
{
    private readonly RenderableLevel _level;
    private readonly WorldRenderTarget _world = new();
    private readonly TerrainRenderer _terrain;
    private readonly List<MobileEntity> _vehicles = [];
    private readonly List<VisualEffectEntity> _blasts = [];
    private int _tick;

    /// <summary>Builds a small isolated level using the regular terrain and model renderers.</summary>
    internal GraphicsBenchmarkScene(GraphicsDevice device)
    {
        var map = new GameMap(64, 40);
        for (int y = 0; y < map.HeightInTiles; y++)
        {
            for (int x = 0; x < map.WidthInTiles; x++)
            {
                map.Tiles[x, y] = new MapTile
                {
                    Terrain = y is >= 16 and <= 23 ? TerrainAttribute.Road : TerrainAttribute.Open,
                };
            }
        }

        var level = new GameLevel(map);
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.Remnants, 0));
        int[] buildings = [72, 75, 78, 81, 84];
        for (int i = 0; i < 20; i++)
        {
            var definition = BuildingDefinitionCatalog.Get(buildings[i % buildings.Length]);
            var position = FixedVector2.FromPixels(160 + i % 10 * 192, i < 10 ? 385 : 890);
            map.AddEntity(new Building(position, definition.MaximumHitPoints, 0, definition.Id, definition.SpriteId));
        }

        int[] vehicles = [53, 54, 48, 51];
        for (int i = 0; i < 48; i++)
        {
            var unit = UnitFactory.Create(UnitDefinitionCatalog.Get(vehicles[i % vehicles.Length]),
                FixedVector2.Zero, 0, new Guid(i + 1, 0, 0, new byte[8]), 0);
            _vehicles.Add(unit);
            map.AddEntity(unit);
        }

        _terrain = new TerrainRenderer(device);
        _level = new RenderableLevel(level, new Texture2D(device, 32, 32), ownsTileset: true);
    }

    /// <summary>Pans the camera along the road at the selected world resolution.</summary>
    internal void Draw(SpriteBatch batch, GraphicsBenchmark test, float scale)
    {
        double seconds = test.Seconds;
        for (int i = 0; i < _vehicles.Count; i++)
        {
            int lane = i % 3;
            int x = (int)(seconds * 60 + i / 3 * 128 + lane * 49) % 2048;
            var unit = _vehicles[i];
            unit.ApplyMovement(FixedVector2.FromPixels(x, 555 + lane * 85), FixedVector2.FromPixels(1, 0), 64);
            if (unit.SecondarySprite is { } turret) turret.Angle = 64;
        }

        UpdateBlasts((int)(seconds * GameRules.TicksPerSecond));

        _world.Begin(batch.GraphicsDevice, scale);
        Viewport viewport = batch.GraphicsDevice.Viewport;
        float zoom = Math.Max(viewport.Width / 1536f, viewport.Height / 960f);
        int width = (int)Math.Ceiling(viewport.Width / zoom);
        int height = (int)Math.Ceiling(viewport.Height / zoom);
        var area = new Rectangle(810 + (int)(seconds * 84) - width / 2, 640 - height / 2, width, height);
        _level.ModelView = new ModelView(zoom, RasterizerState.CullNone, test.Quality,
            Terrain: _terrain.Select(TerrainStyle.DryRiver, test.Quality));

        batch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Matrix.CreateScale(zoom));
        _level.Draw(batch, area, animationElapsedTime: TimeSpan.FromSeconds(seconds));
        batch.End();
        _world.End(batch);
    }

    /// <summary>Advances explosions at the game tick rate and restarts the sequence on each pass.</summary>
    private void UpdateBlasts(int tick)
    {
        GameMap map = _level.Level.Map;
        if (tick < _tick)
        {
            foreach (var blast in _blasts) map.RemoveEntity(blast);
            _blasts.Clear();
            _tick = 0;
        }

        while (_tick < tick)
        {
            _tick++;
            for (int i = _blasts.Count - 1; i >= 0; i--)
            {
                var blast = _blasts[i];
                blast.AdvanceTick();
                if (blast.IsComplete)
                {
                    map.RemoveEntity(blast);
                    _blasts.RemoveAt(i);
                }
            }

            if (_tick % 4 == 0)
            {
                var position = FixedVector2.FromPixels(520 + _tick * 89 % 1040, 480 + _tick * 37 % 320);
                var blast = new VisualEffectEntity(position, 0, EffectFactory.ExplosionSpriteId, 6, 12);
                _blasts.Add(blast);
                map.AddEntity(blast);
            }
        }
    }

    /// <summary>Releases only resources owned by the test scene.</summary>
    public void Dispose()
    {
        _world.Dispose();
        _level.Dispose();
        _terrain.Dispose();
    }
}
