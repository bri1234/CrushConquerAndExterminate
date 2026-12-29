using GameCoreLib.Ai;
using GameCoreLib.SpriteFiles;
using GameApp.Assets;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Render;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>Checks the standalone map catalog without accessing an installation.</summary>
public sealed class BundledMapTests
{
    /// <summary>All release maps are embedded and remain available with no user files.</summary>
    [Fact]
    public void EmbeddedMapsNeedNoInstallation()
    {
        var source = new LocalGameAssetSource(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()),
            NullLogger.Instance);
        var data = source.LoadData(CancellationToken.None, _ => { });
        var bundled = data.MultiplayerMaps.Where(m => !m.IsLocal).ToArray();
        Assert.Equal(30, bundled.Length);
        Assert.Equal(bundled.Length, bundled.Select(map => map.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var style in Enum.GetValues<TerrainStyle>().Where(style => style != TerrainStyle.MapArtwork))
            Assert.Equal(6, bundled.Count(map => map.DefaultStyle == style));
        Assert.Equal(bundled.Length, typeof(LocalGameAssetSource).Assembly.GetManifestResourceNames()
            .Count(name => name.EndsWith(".cce", StringComparison.OrdinalIgnoreCase)));
    }
}

#if DEBUG
/// <summary>Exercises the released levels through the graphics loader and simulation.</summary>
public sealed partial class ModelReplayTests
{
    /// <summary>Local files cannot replace bundled maps or break startup with an invalid archive.</summary>
    [TerrainExport]
    public void StandaloneMapsStartMatches()
    {
        var directory = Directory.CreateTempSubdirectory("cce-standalone-");
        try
        {
            var custom = directory.CreateSubdirectory("custom");
            File.WriteAllText(Path.Combine(custom.FullName, "broken.cce"), "invalid");
            File.WriteAllText(Path.Combine(custom.FullName, "TIDAL REACH.cce"), "duplicate");
            var source = new LocalGameAssetSource(directory.FullName, NullLogger.Instance);
            var data = source.LoadData(CancellationToken.None, _ => { });
            using var game = new Game();
            _ = new GraphicsDeviceManager(game) { PreferredDepthStencilFormat = DepthFormat.Depth24 };
            game.RunOneFrame();
            var device = game.GraphicsDevice;
            using var loader = new GameAssetLoader(NullLoggerFactory.Instance);
            var assets = GameAssetSet.Create(device, data, NullLogger.Instance);
            loader.Replace(assets);
            Assert.Same(assets, loader.Current);

            using var catalog = assets.CreateMultiplayerMaps(device);
            Assert.DoesNotContain("BROKEN", catalog.MapNames);
            var bundled = data.MultiplayerMaps.Where(m => !m.IsLocal).ToArray();
            Assert.Equal(bundled.Length, catalog.MapIdentities.Take(bundled.Length)
                .Select(map => map.Fingerprint).Distinct().Count());
            using var terrain = new TerrainRenderer(device);
            using var batch = new SpriteBatch(device);
            GameSpriteFaction[] factions = [GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids];
            var players = Enumerable.Range(1, 8).Select(id => new HeadlessPlayerSetup(
                id, factions[(id - 1) % factions.Length], teamId: id,
                aiSelection: new PlayerAiSelection("argon", "balanced"))).ToArray();

            var layouts = new HashSet<string>();
            foreach (var archive in bundled)
            {
                var map = Assert.IsType<RenderableLevel>(catalog.FindMap(archive.Name));
                Assert.Equal(8, map.Level.StartPositions.Count);
                var starts = map.Level.StartPositions.Select(p => new Point(
                    p.PosX / MapTile.WidthInPixels, p.PosY / MapTile.HeightInPixels)).ToArray();
                var wells = map.Level.Map.Entities.OfType<OilPatch>().Select(o => o.AnchorCell).ToArray();
                Assert.True(layouts.Add(string.Join(" ", starts.OrderBy(p => p.Y).ThenBy(p => p.X))),
                    $"Repeated start layout on {archive.Name}");
                foreach (var start in starts)
                {
                    Point[] nearby = wells.Where(w => (w - start).ToVector2().LengthSquared() == 100).ToArray();
                    Assert.Equal(2, nearby.Length);
                    Assert.True((nearby[0] - nearby[1]).ToVector2().LengthSquared() >= 64);
                    Assert.DoesNotContain(starts, other => other != start &&
                        (other - start).ToVector2().LengthSquared() < 32 * 32);
                }

                Assert.Equal(archive.DefaultStyle, map.ResolveStyle(TerrainStyle.MapArtwork));
                Assert.Equal(TerrainStyle.DryRiver, map.ResolveStyle(TerrainStyle.DryRiver));
                map.ModelView = new ModelView(1, RasterizerState.CullNone, GraphicsQuality.Medium,
                    Terrain: terrain.Select(map.DefaultStyle, GraphicsQuality.Medium));
                batch.Begin();
                map.Draw(batch, device.Viewport.Bounds);
                batch.End();
                var match = HeadlessMatch.Create(new HeadlessMatchSetup(map.Level, players)
                {
                    MapName = archive.Name,
                    StartingForce = HeadlessStartingForce.Standard,
                    StartPositionIndices = players.ToDictionary(player => player.PlayerId, player => player.PlayerId - 1),
                });
                for (int tick = 0; tick < 100; tick++) match.AdvanceTick();
                Assert.Empty(match.CreateResult().AiFailures);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
#endif
