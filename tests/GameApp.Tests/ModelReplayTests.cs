using System.Diagnostics;
using GameApp.Assets;
using GameAssetConversionLib;
using GameCoreLib.Combat;
using GameCoreLib.Production.Prototypes;
using Microsoft.Extensions.Logging.Abstractions;
using GameApp.Sidebar;
using GameCoreLib.Buildings;
using GameCoreLib.Effects;
using GameCoreLib.Enums;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;
using Xunit.Abstractions;

namespace GameApp.Tests;

/// <summary>Replays the same crowded scene through all quality presets on a local DesktopGL device.</summary>
public sealed partial class ModelReplayTests(ITestOutputHelper output)
{
    private const float Zoom = 0.8f;

    /// <summary>Keeps the graphics test opt-in on machines without a display or original game data.</summary>
    private sealed class DesktopReplayAttribute : FactAttribute
    {
        /// <summary>Checks for the explicit local installation path at discovery time.</summary>
        public DesktopReplayAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CCE_RENDER_TEST_INSTALLATION")))
            {
                Skip = "Set CCE_RENDER_TEST_INSTALLATION to enable the DesktopGL replay.";
            }
        }
    }

    /// <summary>A deterministic snapshot of a unit's position and heading.</summary>
    private readonly record struct Pose(FixedVector2 Position, byte Angle);

    /// <summary>Reports synchronized draw times without imposing a hardware-specific performance target.</summary>
    [DesktopReplay]
    public void ReplayCrowdedMap()
    {
        using var game = new Game();
        _ = new GraphicsDeviceManager(game)
        {
            PreferredDepthStencilFormat = DepthFormat.Depth24,
            SynchronizeWithVerticalRetrace = false,
        };
        game.RunOneFrame();
        GraphicsDevice device = game.GraphicsDevice;
        using var texture = new Texture2D(device, 32, 32);
        texture.SetData(Enumerable.Repeat(Color.DarkSlateGray, 1024).ToArray());
        var level = new GameLevel(new GameMap(100, 100));
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.Remnants, 0));
        MobileEntity[] units = CreateArmy(level.Map);
        Pose[][] replay = CaptureMovement(units.Length);

        using var map = new RenderableLevel(level, texture);
        using var batch = new SpriteBatch(device);
        using var rasterizer = new RasterizerState { ScissorTestEnable = true };
        using var target = new RenderTarget2D(device, 1280, 720, false, SurfaceFormat.Color, DepthFormat.Depth24);
        output.WriteLine(device.Adapter.Description);
        using var empty = new ModelCache(device, Path.Combine(AppContext.BaseDirectory, "MissingModels"));
        Assert.Null(empty.Resolve(units[0].DefinitionId, units[0], Zoom));

        Color[]? previous = null;
        foreach (GraphicsQuality preset in Enum.GetValues<GraphicsQuality>())
        {
            map.ModelView = new ModelView(Zoom, rasterizer, preset);
            var samples = new List<double>();
            var sync = new Color[1];
            long draws = 0;
            for (int frame = -90; frame < replay.Length; frame++)
            {
                ApplyFrame(units, replay[Math.Max(0, frame)], frame);
                long before = device.Metrics.DrawCount;
                long start = Stopwatch.GetTimestamp();
                device.SetRenderTarget(target);
                device.Clear(Color.Transparent);
                batch.Begin(samplerState: SamplerState.PointClamp, rasterizerState: rasterizer,
                    transformMatrix: Matrix.CreateScale(Zoom));
                map.Draw(batch, new Rectangle(0, 0, 1600, 900),
                    animationElapsedTime: TimeSpan.FromSeconds(Math.Max(0, frame) / 60.0));
                batch.End();
                device.SetRenderTarget(null);
                target.GetData(0, new Rectangle(0, 0, 1, 1), sync, 0, 1);
                if (frame >= 0)
                {
                    samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }

                draws = device.Metrics.DrawCount - before;
            }

            samples.Sort();
            output.WriteLine($"{preset}, median {samples[60]:F3} ms, p95 {samples[113]:F3} ms, draws {draws}");
            var pixels = new Color[target.Width * target.Height];
            target.GetData(pixels);
            Assert.True(pixels.Count(pixel => pixel != Color.DarkSlateGray && pixel != Color.Transparent) > 50000);
            if (previous is not null)
            {
                int passes = preset == GraphicsQuality.High ? 3 : 1;
                Assert.InRange(draws, 2, passes * units.Length - 1);
                Assert.True(pixels.Zip(previous!).Count(pair => pair.First != pair.Second) > 2000,
                    $"Expected {preset} to produce distinct shading.");
            }

            previous = pixels;
        }
    }

    /// <summary>Checks the compiled artwork and replays combat without any legacy sprites.</summary>
    [DesktopReplay]
    public void RenderReplacementsWithoutOriginalSprites()
    {
        using var game = new Game();
        _ = new GraphicsDeviceManager(game);
        game.Content.RootDirectory = "Content";
        game.RunOneFrame();
        GraphicsDevice device = game.GraphicsDevice;
        Assert.Equal(512, game.Content.Load<Texture2D>("MapCursors").Width);
        foreach (string faction in new[] { "Remnants", "Ashborn", "Mechanoids" })
        {
            var atlas = game.Content.Load<Texture2D>($"Sidebar/{faction}Icons");
            var cell = new Color[128 * 128];
            for (int id = 0; id <= 111; id++)
            {
                if (id is (> 43 and < 56) or (> 100 and < 107) || id == 111 && faction != "Ashborn")
                {
                    continue;
                }

                atlas.GetData(0, GameSidebarIconSet.Cell(id), cell, 0, cell.Length);
                Assert.Contains(cell, pixel => pixel.A > 128);
            }
        }

        using var texture = new Texture2D(device, 32, 32);
        using var batch = new SpriteBatch(device);
        using var target = new RenderTarget2D(device, 256, 256);
        var level = new GameLevel(new GameMap(32, 32));
        using var map = new RenderableLevel(level, texture);
        var blast = new VisualEffectEntity(FixedVector2.FromPixels(224, 224), 0, 5, 1, 19);
        var flame = new VisualEffectEntity(FixedVector2.FromPixels(180, 160), 0, 98, 7, 10);
        level.Map.AddEntity(blast);
        level.Map.AddEntity(flame);
        uint state = blast.RandomState;

        Color[] Render(GraphicsQuality quality, IReadOnlySet<Guid>? visible = null)
        {
            map.ModelView = new ModelView(1, RasterizerState.CullNone, quality);
            device.SetRenderTarget(target);
            device.Clear(Color.Black);
            batch.Begin();
            map.Draw(batch, new Rectangle(96, 96, 256, 256), false, false, visibleEntityIds: visible);
            batch.End();
            device.SetRenderTarget(null);
            var pixels = new Color[target.Width * target.Height];
            target.GetData(pixels);
            return pixels;
        }

        blast.RestoreElapsedTicks(blast.DurationTicks / 3);
        Color[] high = Render(GraphicsQuality.High);
        Assert.Contains(high, pixel => pixel.R > 128);
        Assert.False(high.SequenceEqual(Render(GraphicsQuality.Low)));
        Assert.True(high.SequenceEqual(Render(GraphicsQuality.High)));
        Assert.Equal(state, blast.RandomState);
        Assert.True(Render(GraphicsQuality.Medium, new HashSet<Guid>()).All(pixel => pixel == Color.Black));
        blast.RestoreElapsedTicks(blast.DurationTicks);
        flame.RestoreElapsedTicks(flame.DurationTicks);
        Assert.True(Render(GraphicsQuality.High).All(pixel => pixel == Color.Black));
    }

    /// <summary>Every structure must build and recycle without requesting even a single sprite.</summary>
    [DesktopReplay]
    public void BuildingsShareReversibleConstructionAtEveryQuality()
    {
        using var game = new Game();
        _ = new GraphicsDeviceManager(game) { PreferredDepthStencilFormat = DepthFormat.Depth24 };
        game.RunOneFrame();
        var device = game.GraphicsDevice;
        using var texture = new Texture2D(device, 32, 32);
        texture.SetData(Enumerable.Repeat(Color.DarkSlateGray, 1024).ToArray());
        using var batch = new SpriteBatch(device);
        using var target = new RenderTarget2D(device, 1400, 1400, false, SurfaceFormat.Color, DepthFormat.Depth24);
        var level = new GameLevel(new GameMap(64, 64));
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.Remnants, 0));
        using var map = new RenderableLevel(level, texture);
        var structures = new List<StructureEntity>();
        foreach (BuildingDefinition definition in BuildingDefinitionCatalog.All)
        {
            int index = structures.Count;
            var point = FixedVector2.FromPixels(100 + index % 7 * 200, 125 + index / 7 * 200);
            var building = StructureFactory.Create(definition, point, 0);
            structures.Add(building);
            level.Map.AddEntity(building);
        }

        Assert.Equal(49, structures.Count);
        foreach (var quality in Enum.GetValues<GraphicsQuality>())
        {
            map.ModelView = new ModelView(1, RasterizerState.CullNone, quality);
            Color[] halfway = Render(StructureState.Constructing, 50);
            Assert.True(halfway.SequenceEqual(Render(StructureState.Recycling, 50)));
            Assert.False(halfway.SequenceEqual(Render(StructureState.Constructing, 5)));
            Color[] finished = Render(StructureState.Constructing, 100);
            Assert.False(halfway.SequenceEqual(finished));
            Assert.True(finished.SequenceEqual(Render(StructureState.Recycling, 100)));

            // Steam and discharges only appear once a completed building starts operating.
            Assert.False(finished.SequenceEqual(Render(StructureState.Operational, 100)));
        }

        Color[] Render(StructureState state, int percent)
        {
            foreach (var building in structures)
            {
                building.State = state;
                building.ConstructionProgress = Fixed64.FromRaw(Fixed64.OneRaw * percent / 100);
            }

            device.SetRenderTarget(target);
            device.Clear(Color.DarkSlateGray);
            batch.Begin();
            map.Draw(batch, target.Bounds, animationElapsedTime: TimeSpan.FromSeconds(1.25));
            batch.End();
            device.SetRenderTarget(null);
            var pixels = new Color[target.Width * target.Height];
            target.GetData(pixels);
            return pixels;
        }
    }

    /// <summary>Placement uses one stationary translucent surface with a validity tint.</summary>
    [DesktopReplay]
    public void PreviewShowsPlacementValidityWithoutChangingTheMap()
    {
        using var game = new Game();
        _ = new GraphicsDeviceManager(game);
        game.RunOneFrame();
        var device = game.GraphicsDevice;
        using var texture = new Texture2D(device, 32, 32);
        using var batch = new SpriteBatch(device);
        using var target = new RenderTarget2D(device, 256, 256, false, SurfaceFormat.Color, DepthFormat.Depth24);
        var level = new GameLevel(new GameMap(32, 32));
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.Remnants, 0));
        using var map = new RenderableLevel(level, texture);
        map.ModelView = new ModelView(1, RasterizerState.CullNone);
        var valid = Render(true, 0);
        var blocked = Render(false, 0);
        var later = Render(true, 3);
        // Drivers can round a few shared edges differently on the first draw.
        Assert.InRange(valid.Zip(later).Count(pair => pair.First != pair.Second), 0, 3);
        Assert.True(valid.Count(pixel => pixel.A is >= 139 and <= 141 && pixel.G > pixel.R) > 1000);
        Assert.True(blocked.Count(pixel => pixel.A is >= 139 and <= 141 && pixel.R > pixel.G) > 1000);
        Assert.Empty(level.Map.Entities);

        Color[] Render(bool canPlace, int seconds)
        {
            device.SetRenderTarget(target);
            device.Clear(Color.Transparent);
            batch.Begin();
            map.DrawPrepared(batch, target.Bounds, [], drawTerrainLayer: false, drawOverlayLayer: false,
                animationElapsedTime: TimeSpan.FromSeconds(seconds),
                buildingPreview: (72, 0, FixedVector2.FromPixels(128, 150), canPlace));
            batch.End();
            device.SetRenderTarget(null);
            var pixels = new Color[target.Width * target.Height];
            target.GetData(pixels);
            return pixels;
        }
    }

    /// <summary>A local import remains playable after the original installation is detached.</summary>
    [DesktopReplay]
    public void OneMapIsEnoughToImport()
    {
        var installation = Kknd2Installation.Resolve(Environment.GetEnvironmentVariable("CCE_RENDER_TEST_INSTALLATION")!);
        var directory = Directory.CreateTempSubdirectory("cce-map-");
        try
        {
            var source = directory.CreateSubdirectory("source");
            var multi = source.CreateSubdirectory(Path.Combine("LEVELS", "Multi"));
            File.Copy(installation.MultiplayerLevelPaths[0], Path.Combine(multi.FullName, "arena.lpm"));
            string maps = Path.Combine(directory.FullName, "maps");
            string layouts = Path.Combine(maps, "layouts");
            MapConverterApp.MapConversion.Convert(Path.Combine(multi.FullName, "arena.lpm"), layouts, CancellationToken.None);
            Assert.Single(Directory.GetFiles(layouts, "*.cce"));
            Assert.Single(source.EnumerateFiles("*", SearchOption.AllDirectories));
            source.Delete(recursive: true);

            var loader = new LocalGameAssetSource(maps, NullLogger.Instance);
            GameAssetData data = loader.LoadData(CancellationToken.None, _ => { });
            using var game = new Game();
            _ = new GraphicsDeviceManager(game) { PreferredDepthStencilFormat = DepthFormat.Depth24 };
            game.RunOneFrame();
            var device = game.GraphicsDevice;
            using var assets = GameAssetSet.Create(device, data, NullLogger.Instance);
            using var catalog = assets.CreateMultiplayerMaps(device);
            Assert.Contains("TIDAL REACH", catalog.MapNames);
            var level = Assert.IsType<RenderableLevel>(catalog.FindMap("Layout_arena"));
            Assert.Equal(TerrainStyle.GreenDelta, level.ResolveStyle(TerrainStyle.MapArtwork));
            using var batch = new SpriteBatch(device);
            batch.Begin();
            level.Draw(batch, device.Viewport.Bounds);
            batch.End();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Draws all upper assemblies, flight types, crash debris and neutral scenery on a blank map.</summary>
    [DesktopReplay]
    public void RenderProceduralObjects()
    {
        using var game = new Game();
        _ = new GraphicsDeviceManager(game) { PreferredDepthStencilFormat = DepthFormat.Depth24 };
        game.RunOneFrame();
        var device = game.GraphicsDevice;
        using var texture = new Texture2D(device, 32, 32);
        using var batch = new SpriteBatch(device);
        using var target = new RenderTarget2D(device, 1320, 665, false, SurfaceFormat.Color, DepthFormat.Depth24);
        var level = new GameLevel(new GameMap(64, 64));
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.Remnants, 0));
        using var map = new RenderableLevel(level, texture);
        for (int i = 0; i < 33; i++)
        {
            var configuration = new PrototypeConfiguration(PrototypeChassisSize.Large, i);
            var point = FixedVector2.FromPixels(60 + i / 3 * 120, 80 + i % 3 * 125);
            var unit = UnitFactory.Create(UnitDefinitionCatalog.Get(139 + i % 3), point, 0,
                Guid.NewGuid(), 0, configuration.ToConfigurationWord());
            unit.ApplyRotation(91);
            unit.SecondarySprite!.Angle = 53;
            level.Map.AddEntity(unit);
        }

        int[] weapons = [5, 7, 8, 15, 27, 28, 55, 62, 71, 79, 80, 82];
        int spacing = target.Width / weapons.Length;
        for (int i = 0; i < weapons.Length; i++)
        {
            int id = weapons[i];
            var point = FixedVector2.FromPixels(spacing / 2 + spacing * i, 455);
            var shot = new Projectile(point, 0, 102, id, Guid.NewGuid(), Guid.Empty,
                FixedVector2.FromPixels(spacing / 2 + 70 + spacing * i, 450), new int[5]);
            shot.RestoreFlightState(5, 10, 25, 0, 0, FixedVector2.FromPixels(spacing * i, 465));
            level.Map.AddEntity(shot);
        }

        var bunker = new TechBunker(FixedVector2.FromPixels(180, 555), 0, 16);
        bunker.Open(0);
        level.Map.AddEntity(bunker);
        level.Map.AddEntity(new TechBunker(FixedVector2.FromPixels(60, 555), 0, 16));
        level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(300, 555), 0, 16));
        level.Map.AddEntity(new GroundDecalEntity(FixedVector2.FromPixels(420, 555), 0, 1, 0));
        level.Map.AddEntity(new FallingAircraftWreckEntity(FixedVector2.FromPixels(540, 555), 0,
            241, Guid.NewGuid(), 124, 32, 20));
        var building = StructureFactory.Create(BuildingDefinitionCatalog.Get(72), FixedVector2.FromPixels(700, 555), 0);
        building.ApplyDamage(building.HitPoints);
        building.State = StructureState.Destroying;
        building.EnterDestructionPhase(DestructionPhase.StructureDeath);
        for (int tick = 0; tick < 3; tick++)
        {
            building.AdvanceDestructionTick();
        }

        level.Map.AddEntity(building);

        foreach (var quality in Enum.GetValues<GraphicsQuality>())
        {
            map.ModelView = new ModelView(1, RasterizerState.CullNone, quality);
            device.SetRenderTarget(target);
            device.Clear(Color.DarkSlateGray);
            batch.Begin();
            map.DrawPrepared(batch, target.Bounds, EntityRenderer.OrderEntities(level.Map.Entities),
                false, false, animationElapsedTime: TimeSpan.FromSeconds(1),
                buildingPreview: (72, 0, FixedVector2.FromPixels(950, 565), true));
            map.DrawPrepared(batch, target.Bounds, [], false, false,
                buildingPreview: (72, 0, FixedVector2.FromPixels(1170, 565), false));
            batch.End();
            device.SetRenderTarget(null);
            var pixels = new Color[target.Width * target.Height];
            target.GetData(pixels);
            if (Environment.GetEnvironmentVariable("CCE_RENDER_OUTPUT") is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
                using var file = File.Create(Path.Combine(directory, $"CCE-Models-{quality}.png"));
                target.SaveAsPng(file, target.Width, target.Height);
            }

            Assert.DoesNotContain(Color.Magenta, pixels);
            for (int i = 0; i < 33; i++)
            {
                var cell = new Color[100 * 100];
                target.GetData(0, new Rectangle(10 + 120 * (i / 3), 10 + 125 * (i % 3), 100, 100),
                    cell, 0, cell.Length);
                Assert.True(cell.Count(pixel => pixel != Color.DarkSlateGray) > 400);
            }

            for (int i = 0; i < weapons.Length; i++)
            {
                var cell = new Color[100 * 70];
                target.GetData(0, new Rectangle((spacing - 100) / 2 + spacing * i, 380, 100, 70), cell, 0, cell.Length);
                Assert.Contains(cell, pixel => pixel != Color.DarkSlateGray);
            }
        }
    }

    /// <summary>Builds a repeated mix of eight infantry and vehicle slots per row.</summary>
    private static MobileEntity[] CreateArmy(GameMap map)
    {
        int[] definitions = [54, 6, 53, 52, 54, 9, 15, 51];
        var units = new MobileEntity[240];
        for (int i = 0; i < units.Length; i++)
        {
            int id = definitions[(i % 20 + i / 20 * 3) % definitions.Length];
            units[i] = UnitFactory.Create(UnitDefinitionCatalog.Get(id), FixedVector2.Zero,
                0, new Guid(i + 1, 0, 0, new byte[8]), 0);
            map.AddEntity(units[i]);
        }

        return units;
    }

    /// <summary>Prepares 120 repeatable frames outside the timed draw loop.</summary>
    private static Pose[][] CaptureMovement(int count)
    {
        var replay = new Pose[120][];
        for (int frame = 0; frame < replay.Length; frame++)
        {
            replay[frame] = new Pose[count];
            for (int i = 0; i < count; i++)
            {
                var point = FixedVector2.FromPixels(50 + i % 20 * 74 + frame / 3, 50 + i / 20 * 67);
                replay[frame][i] = new Pose(point, (byte)(64 + 16 * Math.Sin((frame + i) * 0.06)));
            }
        }

        return replay;
    }

    /// <summary>Applies a frame including independently rotating weapons.</summary>
    private static void ApplyFrame(MobileEntity[] units, Pose[] poses, int frame)
    {
        for (int i = 0; i < units.Length; i++)
        {
            units[i].ApplyMovement(poses[i].Position, FixedVector2.FromPixels(1, 0), poses[i].Angle);
            // Stagger bursts to exercise depth-tested flashes and batched recoil under load.
            int step = (frame + i + 90) % 30;
            units[i].FiringTicks = Math.Max(0, 5 - step);
            if (step == 0)
            {
                units[i].ShotSequence++;
            }

            if (units[i].SecondarySprite is { } weapon)
            {
                weapon.Angle = (byte)(64 + frame);
            }
        }
    }
}
