#if DEBUG
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>Exercises the oil sprites after the high-quality lighting pass has reused its render targets.</summary>
public sealed partial class ModelReplayTests
{
    /// <summary>Checks exposed oil contrast, animation, depletion and the absence of a patch beneath an extractor.</summary>
    [TerrainExport]
    public void OilRemainsVisibleAcrossFrames()
    {
        using var game = new Game();
        _ = new GraphicsDeviceManager(game) { PreferredDepthStencilFormat = DepthFormat.Depth24 };
        game.RunOneFrame();
        var device = game.GraphicsDevice;
        using var batch = new SpriteBatch(device);
        using var terrain = new TerrainRenderer(device);
        using var level = new RenderableLevel(new GameLevel(new GameMap(8, 8)),
            new Texture2D(device, 32, 32), ownsTileset: true);
        using var target = new RenderTarget2D(device, 128, 128, false, SurfaceFormat.Color, DepthFormat.Depth24);
        level.ModelView = new ModelView(1, RasterizerState.CullNone, GraphicsQuality.High,
            Terrain: terrain.Select(TerrainStyle.GreenDelta, GraphicsQuality.High));
        var oil = new OilPatch(FixedVector2.FromPixels(128, 128), 0, 16);
        level.Level.Map.AddEntity(oil);

        Color[] first = Capture(0);
        Color[] active = Capture(.7);
        Assert.NotEqual(first, active);
        Assert.True(active[64 * 128 + 64].R < 30);

        oil.ExtractOil(OilPatch.MaximumOilContent);
        Color[] dry = Capture(.7);
        Assert.Equal(dry, Capture(1.2));
        Assert.NotEqual(active, dry);

        oil.Occupy(Guid.NewGuid());
        Color[] occupied = Capture(.7);
        Assert.NotEqual(dry, occupied);
        Assert.Equal(Capture(.7, false), occupied);
        Assert.Equal(occupied[44 * 128 + 30], active[44 * 128 + 30]);

        int highlights = active.Zip(occupied).Count(pair => pair.First.R > pair.Second.R + 70
            && pair.First.G > pair.Second.G + 40);
        Assert.True(highlights > 40, $"Only {highlights} pixels of the rim stand out from the terrain.");

        // Exclude foliage so the test only compares pixels of the ground and the source.
        Color[] Capture(double seconds, bool entities = true)
        {
            device.SetRenderTarget(target);
            device.Clear(Color.Black);
            batch.Begin();
            level.Draw(batch, new Rectangle(64, 64, 128, 128), drawOverlayLayer: false,
                drawEntities: entities, animationElapsedTime: TimeSpan.FromSeconds(seconds));
            batch.End();
            device.SetRenderTarget(null);
            var pixels = new Color[128 * 128];
            target.GetData(pixels);
            return pixels;
        }
    }
}
#endif
