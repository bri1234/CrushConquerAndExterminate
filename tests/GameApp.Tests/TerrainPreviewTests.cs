using GameApp.Application;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;
#if DEBUG
using GameApp.Diagnostics.Terrain;
#endif

namespace GameApp.Tests;

/// <summary>Checks terrain interpolation independently of the graphics device.</summary>
public sealed class TerrainPreviewTests
{
    /// <summary>Uniform materials, including odd-sized mip levels, must stay neutral at the atlas seams.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(16)]
    public void DetailEncodingKeepsSwatchesSeparate(int side)
    {
        Color[] swatches = [Color.White, Color.Black, Color.Green, Color.Orange];
        var pixels = new Color[side * side];
        for (int i = 0; i < pixels.Length; i++)
        {
            int quadrant = (i % side < side / 2 ? 0 : 1) + (i / side < side / 2 ? 0 : 2);
            pixels[i] = swatches[quadrant];
        }

        TerrainArt.EncodeDetail(pixels, side);

        Assert.All(pixels, pixel => Assert.Equal(128, pixel.A));
    }

    /// <summary>Only alpha carries the signed difference from nearby texels. RGB remains available for downsampling.</summary>
    [Fact]
    public void DetailEncodingPreservesColourAndEdgeDirection()
    {
        const int side = 12;
        var pixels = Enumerable.Repeat(new Color(100, 100, 100), side * side).ToArray();
        int center = side * 2 + 2;
        pixels[center] = new Color(180, 180, 180);

        TerrainArt.EncodeDetail(pixels, side);

        Assert.Equal(new Color(180, 180, 180, 208), pixels[center]);
        Assert.Equal(new Color(100, 100, 100, 108), pixels[center + 1]);
        Assert.Equal(new Color(100, 100, 100, 108), pixels[center - 1]);
    }

    /// <summary>Keeps the review scene out of normal and release startup.</summary>
    [Fact]
    public void PreviewRequiresAnExplicitDebugFlag()
    {
        Assert.False(ApplicationCommandLineOptions.Parse([]).TerrainPreview);
        var options = ApplicationCommandLineOptions.Parse(["--terrain-preview"]);
#if DEBUG
        Assert.True(options.TerrainPreview);
#else
        Assert.False(options.TerrainPreview);
#endif
    }

    /// <summary>Ensures every terrain behaviour maps to presentation data without modifying the map.</summary>
    [Fact]
    public void LayoutIsIndependentOfTileIdsAndStable()
    {
        var types = Enum.GetValues<TerrainAttribute>();
        var map = new GameMap(types.Length, 3);
        for (int x = 0; x < types.Length; x++)
        {
            map.Tiles[x, 1].Terrain = types[x];
            if (types[x] != TerrainAttribute.Open)
                Assert.NotEqual(Color.Transparent, TerrainLayout.Surface(types[x]));
            _ = TerrainLayout.Detail(map, x, 1);
        }

        Scenery[] first = TerrainLayout.Populate(map).ToArray();
        Assert.Contains(first, obj => obj.Kind == SceneryKind.Outcrop);
        for (int x = 0; x < types.Length; x++)
        {
            map.Tiles[x, 1].TerrainTileId = x + 17;
            map.Tiles[x, 1].OverlayTileId = 24;
        }

        Assert.Equal(first, TerrainLayout.Populate(map));
        Assert.Equal(types, Enumerable.Range(0, types.Length).Select(i => map.Tiles[i, 1].Terrain));
    }

    /// <summary>The eight encoded normals point towards the lower ground in screen coordinates.</summary>
    [Theory]
    [InlineData(TerrainAttribute.CliffSouth, 0, 1)]
    [InlineData(TerrainAttribute.CliffNorth, 0, -1)]
    [InlineData(TerrainAttribute.CliffEast, 1, 0)]
    [InlineData(TerrainAttribute.CliffWest, -1, 0)]
    [InlineData(TerrainAttribute.CliffNorthEast, 1, -1)]
    [InlineData(TerrainAttribute.CliffNorthWest, -1, -1)]
    [InlineData(TerrainAttribute.CliffSouthEast, 1, 1)]
    [InlineData(TerrainAttribute.CliffSouthWest, -1, 1)]
    public void CliffDirectionsFollowTheDrop(TerrainAttribute type, int x, int y)
    {
        Color detail = TerrainLayout.Detail(new GameMap(3, 3), 1, 1, type);
        var downhill = new Vector2(detail.R - 128, detail.B - 128) / 127;
        Assert.Equal(255, detail.G);
        Assert.InRange(Vector2.Distance(Vector2.Normalize(new Vector2(x, y)), downhill), 0, .005f);
    }

    /// <summary>Only the exposed part of a mixed bank can carry a full-height foreground sprite.</summary>
    [Fact]
    public void RockSpritesStopAtInsideCorners()
    {
        var map = new GameMap(10, 5);
        for (int x = 0; x < 10; x++)
            map.Tiles[x, 1].Terrain = x < 3 ? TerrainAttribute.CliffSouth : TerrainAttribute.CliffNorth;
        map.Tiles[3, 1].Terrain = TerrainAttribute.CliffSouthWest;
        map.Tiles[3, 2].Terrain = TerrainAttribute.CliffSouthWest;
        map.Tiles[3, 3].Terrain = TerrainAttribute.CliffWest;

        foreach (var style in new[] { TerrainStyle.GreenDelta, TerrainStyle.DryRiver })
        {
            Assert.Equal(TerrainAttribute.CliffWest, TerrainLayout.VisualType(map, 3, 1, style));
            var wall = Assert.Single(TerrainLayout.Populate(map, style),
                obj => obj.Kind is SceneryKind.Cliff or SceneryKind.Outcrop);
            Assert.Equal(SceneryKind.Cliff, wall.Kind);
            Assert.Equal(1.5f, wall.X);
        }

        Assert.Equal(TerrainAttribute.CliffSouthWest, map.Tiles[3, 1].Terrain);
    }

    /// <summary>Large obstacles stay on blocked cells and remain spaced apart in dense clusters.</summary>
    [Fact]
    public void StationsLeaveTravelLanesClear()
    {
        var map = new GameMap(32, 25);
        for (int y = 0; y < map.HeightInTiles; y++)
        {
            for (int x = 0; x < map.WidthInTiles; x++)
            {
                map.Tiles[x, y].Terrain = x % 7 == 0 ? TerrainAttribute.Road : TerrainAttribute.Impassable;
            }
        }

        var stations = TerrainLayout.Populate(map).Where(s => s.Kind == SceneryKind.Station).ToArray();
        Assert.NotEmpty(stations);
        foreach (var station in stations)
        {
            Assert.InRange((int)station.X % 7, 2, 5);
            Assert.DoesNotContain(stations, other => other != station &&
                Math.Abs(station.X - other.X) < 7 && Math.Abs(station.Y - other.Y) < 4.5f);
        }
    }

    /// <summary>City canals join across blocked strips without changing movement or spawning debris in the channel.</summary>
    [Fact]
    public void CityCanalsOnlyAffectAppearance()
    {
        var map = new GameMap(8, 6);
        for (int y = 1; y <= 3; y++)
        {
            for (int x = 0; x < map.WidthInTiles; x++)
            {
                map.Tiles[x, y].Terrain = TerrainAttribute.NoGo;
            }
        }

        const TerrainStyle city = TerrainStyle.RuinedCity;
        Assert.Equal(TerrainAttribute.CliffSouth, TerrainLayout.VisualType(map, 4, 1, city));
        Assert.Equal(TerrainAttribute.DeepWater, TerrainLayout.VisualType(map, 4, 2, city));
        Assert.Equal(TerrainAttribute.CliffNorth, TerrainLayout.VisualType(map, 4, 3, city));
        Assert.DoesNotContain(TerrainLayout.Populate(map, city), o => o.X is > 1 and < 7);
        Assert.Equal(TerrainAttribute.NoGo, TerrainLayout.VisualType(map, 4, 2, TerrainStyle.OchreDesert));
        Assert.Equal(TerrainAttribute.NoGo, map.Tiles[4, 2].Terrain);
    }

    /// <summary>Checks that bridges are paved and free of vegetation, including at the map boundary.</summary>
    [Fact]
    public void CityDecksStayClear()
    {
        var map = new GameMap(4, 3);
        for (int x = 0; x < map.WidthInTiles; x++)
        {
            map.Tiles[x, 1].Terrain = TerrainAttribute.NoBuild;
            map.Tiles[x, 0].Terrain = TerrainAttribute.MediumWater;
            map.Tiles[x, 2].Terrain = TerrainAttribute.MediumWater;
        }

        Assert.Empty(TerrainLayout.Populate(map, TerrainStyle.RuinedCity));
        Assert.Equal(255, TerrainLayout.Surface(TerrainAttribute.NoBuild, TerrainStyle.RuinedCity).R);
        Assert.Equal(0, TerrainLayout.Surface(TerrainAttribute.NoBuild, TerrainStyle.GreenDelta).R);
        Assert.Equal(TerrainAttribute.NoBuild, map.Tiles[0, 1].Terrain);
    }

    /// <summary>Roads over water use a deck while roads beside water keep their shoulder.</summary>
    [Fact]
    public void CrossingRequiresWaterOnBothSides()
    {
        var map = new GameMap(5, 5);
        map.Tiles[2, 2].Terrain = TerrainAttribute.Road;
        map.Tiles[2, 1].Terrain = TerrainAttribute.ShallowWater;
        Assert.Equal(0, TerrainLayout.Detail(map, 2, 2).B);
        map.Tiles[2, 3].Terrain = TerrainAttribute.DeepWater;
        Assert.NotEqual(0, TerrainLayout.Detail(map, 2, 2).B);
        Assert.True(TerrainLayout.Surface(TerrainAttribute.ShallowWater).B <
            TerrainLayout.Surface(TerrainAttribute.MediumWater).B);
        Assert.True(TerrainLayout.Surface(TerrainAttribute.MediumWater).B <
            TerrainLayout.Surface(TerrainAttribute.DeepWater).B);
    }
}

#if DEBUG
/// <summary>Shares the serialized DesktopGL fixture with the model tests.</summary>
public sealed partial class ModelReplayTests
{
    /// <summary>Enables standalone artwork export on machines with a display.</summary>
    private sealed class TerrainExportAttribute : FactAttribute
    {
        /// <summary>Does not require any installed original maps.</summary>
        public TerrainExportAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CCE_RENDER_OUTPUT")))
            {
                Skip = "Set CCE_RENDER_OUTPUT to export the standalone terrain preview.";
            }
        }
    }

    /// <summary>Only the far bank exposes a broad dark wall when viewing a lake from the south.</summary>
    [TerrainExport]
    public void LakeHasOneExposedCliffFace()
    {
        using var game = new Game();
        _ = new GraphicsDeviceManager(game) { PreferredDepthStencilFormat = DepthFormat.Depth24 };
        game.RunOneFrame();
        var device = game.GraphicsDevice;
        using var batch = new SpriteBatch(device);
        using var terrain = new TerrainRenderer(device);
        var map = new GameMap(16, 16);
        for (int x = 0; x < 16; x++)
        {
            for (int y = 2; y < 5; y++)
            {
                map.Tiles[x, y].Terrain = TerrainAttribute.CliffSouth;
                map.Tiles[x, 15 - y].Terrain = TerrainAttribute.CliffNorth;
            }

            for (int y = 5; y < 11; y++) map.Tiles[x, y].Terrain = TerrainAttribute.DeepWater;
        }

        using var level = new RenderableLevel(new GameLevel(map), new Texture2D(device, 32, 32), ownsTileset: true);
        using var target = new RenderTarget2D(device, 512, 512, false, SurfaceFormat.Color, DepthFormat.Depth24);
        level.ModelView = new ModelView(1, RasterizerState.CullNone, GraphicsQuality.Medium,
            Terrain: terrain.Select(TerrainStyle.OliveGrassland, GraphicsQuality.Medium));
        device.SetRenderTarget(target);
        device.Clear(Color.Black);
        batch.Begin();
        level.Draw(batch, target.Bounds, drawEntities: false);
        batch.End();
        device.SetRenderTarget(null);

        // Sample the middle row of each bank, away from the narrow rim and contact shadow.
        var row = new Color[512 * 32];
        target.GetData(0, new Rectangle(0, 3 * 32, 512, 32), row, 0, row.Length);
        double farBank = row.Average(pixel => pixel.G);
        target.GetData(0, new Rectangle(0, 12 * 32, 512, 32), row, 0, row.Length);
        double nearBank = row.Average(pixel => pixel.G);
        Assert.True(nearBank > farBank * 1.4, $"Far bank {farBank:F1}, near bank {nearBank:F1}");
    }

    /// <summary>Detects repeated light and dark bands on a wide, uninterrupted patch of desert.</summary>
    [TerrainExport]
    public void OpenDesertHasNoVisibleSwatchGrid()
    {
        const int width = 1280;
        const int height = 768;
        const float zoom = .5f;
        using var game = new Game();
        _ = new GraphicsDeviceManager(game) { PreferredDepthStencilFormat = DepthFormat.Depth24 };
        game.RunOneFrame();
        var device = game.GraphicsDevice;
        using var batch = new SpriteBatch(device);
        using var target = new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, DepthFormat.Depth24);
        using var terrain = new TerrainRenderer(device);
        using var level = new RenderableLevel(new GameLevel(new GameMap(140, 126)),
            new Texture2D(device, 32, 32), ownsTileset: true);
        level.ModelView = new ModelView(zoom, RasterizerState.CullNone, GraphicsQuality.High,
            Terrain: terrain.Select(TerrainStyle.OchreDesert, GraphicsQuality.High));

        device.SetRenderTarget(target);
        batch.Begin();
        level.Draw(batch, new Rectangle(160, 160, width * 2, height * 2), drawEntities: false, drawOverlayLayer: false);
        batch.End();
        device.SetRenderTarget(null);

        var pixels = new Color[width * height];
        target.GetData(pixels);
        var columns = new double[width];
        var rows = new double[height];
        for (int i = 0; i < pixels.Length; i++)
        {
            Color p = pixels[i];
            double brightness = .3 * p.R + .6 * p.G + .1 * p.B;
            columns[i % width] += brightness / height;
            rows[i / width] += brightness / width;
        }

        // The old shader mirrored a desert swatch every 1 / .278 world cells.
        double pitch = MapTile.WidthInPixels * zoom / .278;
        Assert.InRange(columns.Average(), 75, 90);
        foreach (var axis in new[] { columns, rows })
        {
            Assert.True(BandAmplitude(axis, pitch) < 1);
            Assert.True(BandAmplitude(axis, pitch * 2) < 1);
        }
    }

    /// <summary>Measures periodic brightness variation in colour levels independently of the camera offset.</summary>
    private static double BandAmplitude(double[] axis, double pitch)
    {
        double mean = axis.Average();
        double sine = 0;
        double cosine = 0;
        for (int i = 0; i < axis.Length; i++)
        {
            double phase = Math.Tau * i / pitch;
            sine += (axis[i] - mean) * Math.Sin(phase);
            cosine += (axis[i] - mean) * Math.Cos(phase);
        }

        return 2 * Math.Sqrt(sine * sine + cosine * cosine) / axis.Length;
    }

    /// <summary>Renders both layers and a moving convoy at each preset and several zoom levels.</summary>
    [TerrainExport]
    public void ExportDryRiver()
    {
        string directory = Environment.GetEnvironmentVariable("CCE_RENDER_OUTPUT")!;
        Directory.CreateDirectory(directory);
        using var game = new Game();
        _ = new GraphicsDeviceManager(game) { PreferredDepthStencilFormat = DepthFormat.Depth24 };
        game.RunOneFrame();
        var device = game.GraphicsDevice;

        foreach (var style in Enum.GetValues<TerrainStyle>().Where(s => s != TerrainStyle.MapArtwork))
        foreach (var quality in Enum.GetValues<GraphicsQuality>())
        {
            using var scene = new DryRiverScene(device, quality, style);
            Assert.Equal(640, scene.Map.Level.Map.WidthInPixels);
            Assert.Equal(384, scene.Map.Level.Map.HeightInPixels);
            var view = Capture(2, true, 0, quality.ToString());
            var bare = Capture(2, false, 0);
            Assert.DoesNotContain(Color.Transparent, view);
            Assert.True(view.Distinct().Count() > 10000);
            Assert.True(view.Zip(bare).Count(p => p.First != p.Second) > 40000);
            var later = Capture(2, true, 2.3, quality == GraphicsQuality.High ? "Convoy" : null);
            var laterBare = Capture(2, false, 2.3);
            Assert.True(view.Zip(later).Count(p => p.First != p.Second) > 5000);
            // Moving pixels hidden by the station must remain fixed in the foreground pass.
            int hidden = 0;
            for (int y = 355; y < 436; y++)
            {
                for (int x = 520; x < 685; x++)
                {
                    int i = y * 1280 + x;
                    if (bare[i] != laterBare[i] && view[i] == later[i])
                    {
                        hidden++;
                    }
                }
            }

            Assert.True(hidden > 500, $"Expected station occlusion, found {hidden} pixels.");
            if (quality == GraphicsQuality.High)
            {
                Capture(1, true, 0, "1x");
                Capture(4, true, 0, "4x");
            }

            Color[] Capture(int zoom, bool overlay, double seconds, string? suffix = null)
            {
                using var target = new RenderTarget2D(device, 640 * zoom, 384 * zoom,
                    false, SurfaceFormat.Color, DepthFormat.Depth24);
                device.SetRenderTarget(target);
                device.Clear(Color.Transparent);
                scene.Draw(TimeSpan.FromSeconds(seconds), zoom, Point.Zero, overlay);
                device.SetRenderTarget(null);
                var pixels = new Color[target.Width * target.Height];
                target.GetData(pixels);
                if (suffix is not null)
                {
                    using var stream = File.Create(Path.Combine(directory, $"CCE-{style}-{suffix}.png"));
                    target.SaveAsPng(stream, target.Width, target.Height);
                }

                return pixels;
            }
        }
    }
}
#endif
