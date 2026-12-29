using GameApp.Multiplayer;
using GameCoreLib.Helper;
using GameCoreLib.Map;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>Exercises the installed map path on the same thread as the other DesktopGL tests.</summary>
public sealed partial class ModelReplayTests
{
    /// <summary>Checks all local layouts with every replacement style and the cached overview passes.</summary>
    [DesktopReplay]
    public void RenderStyledMaps()
    {
        string root = Environment.GetEnvironmentVariable("CCE_RENDER_TEST_INSTALLATION")!;
        string? outputDirectory = Environment.GetEnvironmentVariable("CCE_RENDER_OUTPUT");
        string levels = Path.Combine(root, "LEVELS");
        using var game = new Game();
        _ = new GraphicsDeviceManager(game) { PreferredDepthStencilFormat = DepthFormat.Depth24 };
        game.RunOneFrame();
        var device = game.GraphicsDevice;
        using var batch = new SpriteBatch(device);
        using var terrain = new TerrainRenderer(device);
        using var minimap = new MinimapRenderer(device);
        using var lobby = new LobbyMapPreviewRenderer();
        using var target = new RenderTarget2D(device, 1200, 720, false, SurfaceFormat.Color, DepthFormat.Depth24);
        using var unusedAtlas = new Texture2D(device, 32, 32);
        var sample = new Color[64];
        var maps = Directory.GetFiles(Path.Combine(levels, "Multi"), "*.lpm")
            .Concat(Directory.GetFiles(levels, "*.lps")).Order().ToArray();
        Assert.NotEmpty(maps);
        var layouts = maps.Select(path => ImportHelper.ImportKkndLevelData(path).Level).ToArray();
        foreach (var style in Enum.GetValues<TerrainStyle>().Where(s => s != TerrainStyle.MapArtwork))
        {
            for (int i = 0; i < layouts.Length; i++)
            {
                using var map = new RenderableLevel(layouts[i], unusedAtlas);
                var world = MultiplayerMapRules.GetVisibleWorldBounds(map.Level);
                lobby.Prepare(batch, map, style);
                minimap.Prepare(batch, map, style);

                float zoom = 1;
                var area = new Rectangle(world.Center.X - 600, world.Center.Y - 360, 1200, 720);
                map.ModelView = new ModelView(zoom, RasterizerState.CullNone, GraphicsQuality.High,
                    Terrain: terrain.Select(style, GraphicsQuality.High));
                device.SetRenderTarget(target);
                device.Clear(Color.Transparent);
                batch.Begin();
                map.Draw(batch, area, drawEntities: false);
                batch.End();
                device.SetRenderTarget(null);
                target.GetData(0, new Rectangle(600, 360, 8, 8), sample, 0, sample.Length);
                Assert.All(sample, pixel => Assert.Equal(255, pixel.A));

                if (!string.IsNullOrEmpty(outputDirectory) && Path.GetExtension(maps[i]).Equals(".lpm", StringComparison.OrdinalIgnoreCase)
                    && Path.GetFileNameWithoutExtension(maps[i]) is "mlti_03" or "mlti_05" or "mlti_08" or "mlti_13")
                {
                    Directory.CreateDirectory(outputDirectory);
                    using var stream = File.Create(Path.Combine(outputDirectory,
                        $"CCE-{style}-{Path.GetFileNameWithoutExtension(maps[i])}.png"));
                    target.SaveAsPng(stream, target.Width, target.Height);
                }
            }
        }
    }
}
