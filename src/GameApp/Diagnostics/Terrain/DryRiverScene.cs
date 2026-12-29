using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Diagnostics.Terrain;

/// <summary>A small native map with no dependency on imported levels or palettes.</summary>
internal sealed class DryRiverScene : IDisposable
{
    private static readonly string[] Layout =
    [
        "~~~~~...............",
        "~~~~................",
        "~~~.....^^^^^.......",
        "~~~.................",
        "~...................",
        "====================",
        "====================",
        "..............==....",
        "~~.......###..==....",
        "~~~~..........==....",
        "~~~~~.........==....",
        "~~~~..........==....",
    ];

    private readonly MobileEntity[] _convoy;
    private readonly SpriteBatch _batch;
    private readonly GraphicsQuality _quality;
    private readonly TerrainRenderer _terrain;
    internal RenderableLevel Map { get; }

    /// <summary>Creates the atlas and an eastbound column using the normal game models.</summary>
    internal DryRiverScene(GraphicsDevice device, GraphicsQuality quality, TerrainStyle style = TerrainStyle.DryRiver)
    {
        _quality = quality;
        _batch = new SpriteBatch(device);
        var level = new GameLevel(CreateMap());
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.Remnants, 0));
        _terrain = new TerrainRenderer(device) { Placements = SampleObjects };
        _terrain.Select(style, quality);
        Map = new RenderableLevel(level, new Texture2D(device, 32, 32), ownsTileset: true);

        int[] definitions = [53, 54, 48, 54, 51];
        _convoy = new MobileEntity[definitions.Length];
        for (int i = 0; i < definitions.Length; i++)
        {
            var unit = UnitFactory.Create(UnitDefinitionCatalog.Get(definitions[i]), FixedVector2.Zero,
                0, new Guid(i + 1, 0, 0, new byte[8]), 0);
            _convoy[i] = unit;
            level.Map.AddEntity(unit);
        }
    }

    /// <summary>Builds the review layout independently of its illustrative scenery.</summary>
    internal static GameMap CreateMap()
    {
        var map = new GameMap(Layout[0].Length, Layout.Length);
        for (int y = 0; y < map.HeightInTiles; y++)
        {
            for (int x = 0; x < map.WidthInTiles; x++)
            {
                map.Tiles[x, y] = new MapTile
                {
                    Terrain = Layout[y][x] switch
                    {
                        '~' => TerrainAttribute.DeepWater,
                        '=' => TerrainAttribute.Road,
                        '^' => TerrainAttribute.CliffSouth,
                        '#' => TerrainAttribute.Impassable,
                        _ => TerrainAttribute.Open,
                    },
                };
            }
        }

        return map;
    }

    /// <summary>Author the same composition for visual comparisons between terrain styles.</summary>
    private static readonly Scenery[] SampleObjects =
    [
        new(SceneryKind.Cliff, 10.1f, 1.77f, 1.17f),
        new(SceneryKind.Cliff, 19.2f, .43f, .83f),
        new(SceneryKind.Brush, 4.27f, 1.58f, .77f),
        new(SceneryKind.Brush, 7.84f, 3.28f, .68f),
        new(SceneryKind.Brush, 16.28f, 2.4f, .69f),
        new(SceneryKind.Brush, 3.6f, 3.41f, .94f),
        new(SceneryKind.Brush, 3.26f, 8.82f, .98f),
        new(SceneryKind.Brush, 11.39f, 9.52f, .76f),
        new(SceneryKind.Brush, 6.18f, 10.1f, 1.04f),
        new(SceneryKind.Tree, 5.3f, 1.51f, .89f),
        new(SceneryKind.Tree, 4.3f, 2.43f, 1.03f),
        new(SceneryKind.Rocks, 3.78f, 3.56f, .92f),
        new(SceneryKind.Plant, 6.05f, 3.28f, .83f),
        new(SceneryKind.Rocks, 12.98f, 3.34f, 1.08f),
        new(SceneryKind.Plant, 17.11f, 2.17f, 1.13f),
        new(SceneryKind.Rocks, 18.21f, 2.36f, .69f),
        new(SceneryKind.Tree, 2.62f, 6.82f, .97f),
        new(SceneryKind.Station, 10.18f, 7.64f, 1.15f),
        new(SceneryKind.Tree, 5.07f, 8.19f, .87f),
        new(SceneryKind.Tree, 6.27f, 8.89f, 1.2f),
        new(SceneryKind.Rocks, 5.39f, 9.91f, .7f),
        new(SceneryKind.Plant, 7.11f, 10.2f, .89f),
        new(SceneryKind.Plant, 11.84f, 9.24f, .81f),
        new(SceneryKind.Cliff, 18.77f, 10.68f, .94f),
        new(SceneryKind.Scrap, 8.19f, 8.61f, .68f),
        new(SceneryKind.Outcrop, 18.79f, 2.45f, .92f),
        new(SceneryKind.Thicket, 5.94f, 9.79f, .83f),
        new(SceneryKind.Brush, 2.21f, 4.16f, .83f, true),
        new(SceneryKind.Brush, 4.57f, 9.23f, .72f, true),
        new(SceneryKind.Brush, 5.41f, 11.28f, 1.15f, true),
        new(SceneryKind.Brush, 12.57f, 3.47f, 1.12f, true),
        new(SceneryKind.Brush, 1.18f, 7.87f, .61f, true),
        new(SceneryKind.Brush, 8.56f, 9.72f, .85f, true),
        new(SceneryKind.Brush, 18.17f, 8.99f, .74f, true),
        new(SceneryKind.Brush, 17.12f, 11.64f, .96f, true),
        new(SceneryKind.Rocks, 8.19f, 3.03f, .64f, true),
        new(SceneryKind.Plant, 13.45f, 2.99f, .54f, true),
        new(SceneryKind.Rocks, 16.68f, 8.74f, .49f, true),
        new(SceneryKind.Plant, 17.36f, 8.76f, .72f, true),
        new(SceneryKind.Rocks, 8.25f, 9.17f, .61f, true),
        new(SceneryKind.Rocks, 11.87f, 10.04f, .43f, true),
        new(SceneryKind.Plant, 2.08f, 7.86f, .68f, true),
        new(SceneryKind.Plant, 4.82f, 3.52f, .59f, true),
    ];

    /// <summary>Drives a visual loop without running a match or modifying pathfinding.</summary>
    internal void Draw(TimeSpan time, float zoom, Point origin, bool overlay = true)
    {
        int length = Map.Level.Map.WidthInPixels + 128;
        for (int i = 0; i < _convoy.Length; i++)
        {
            var unit = _convoy[i];
            int x = (int)((time.TotalSeconds * 41 + i * 143 + 135) % length) - 64;
            unit.ApplyMovement(FixedVector2.FromPixels(x, 187), FixedVector2.FromPixels(1, 0), 64);
            if (unit.SecondarySprite is { } turret)
            {
                turret.Angle = 64;
            }
        }

        var viewport = _batch.GraphicsDevice.Viewport;
        var area = new Rectangle(origin.X, origin.Y, (int)Math.Ceiling(viewport.Width / zoom),
            (int)Math.Ceiling(viewport.Height / zoom));
        Map.ModelView = new ModelView(zoom, RasterizerState.CullNone, _quality, Terrain: _terrain);
        _batch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: Matrix.CreateScale(zoom));
        Map.Draw(_batch, area, drawOverlayLayer: overlay, animationElapsedTime: time);
        _batch.End();
    }

    /// <summary>Releases terrain resources and the model cache.</summary>
    public void Dispose()
    {
        _terrain.Dispose();
        Map.Dispose();
        _batch.Dispose();
    }
}
