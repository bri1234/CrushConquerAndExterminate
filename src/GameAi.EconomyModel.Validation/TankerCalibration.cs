using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.Validation;

/// <summary>
/// Game and model deliveries for one distribution of tankers over the calibration sources. The resources
/// are those paid after the warm-up, when the tankers' start positions no longer matter.
/// </summary>
public sealed record TankerCalibrationSample(string Case, int[] TankersPerSource, int? GameFirstDeliveryTick,
    int? ModelFirstDeliveryTick, long GameResources, long ModelResources, double RelativeError);

/// <summary>Fitted source travel times and their errors; the times belong to this map layout, not to the game rules.</summary>
public sealed record TankerCalibrationReport(EconomyOilSource[] Sources, TankerCalibrationSample[] Samples,
    int WarmupTicks, int DurationTicks, string Geometry);

/// <summary>Measures real tanker movement, docking and delivery and fits the model's source travel times.</summary>
/// <remarks>
/// The dock ticks the measurement supports are kept in <see cref="TankerDocking"/>, which the captured
/// game definitions use.
/// </remarks>
public static class TankerCalibration
{
    private const int StationX = 10, StationY = 12;
    private static readonly (int X, int Y)[] Extractors = [(17, 12), (30, 12)];

    /// <summary>Fits each source on a one-tanker trace and compares further tanker distributions out of sample.</summary>
    public static TankerCalibrationReport Measure(EconomyDefinitions definitions, int warmupTicks = 3000, int durationTicks = 12000,
        CancellationToken cancellationToken = default)
    {
        if (warmupTicks < 1 || durationTicks < warmupTicks + 3000)
        {
            throw new ArgumentOutOfRangeException(nameof(durationTicks));
        }

        (string Case, int[] Tankers)[] cases =
            [("near", [1, 0]), ("far", [0, 1]), ("both", [1, 1]), ("near, two tankers", [2, 0]), ("near, three tankers", [3, 0]),
            ("near, four tankers", [4, 0]), ("far, three tankers", [0, 3]), ("far, four tankers", [0, 4])];
        var games = cases.Select(c => RunGame(c.Tankers, durationTicks, cancellationToken)).ToArray();
        EconomyOilSource[] sources = [Fit(definitions, 0, games[0], warmupTicks), Fit(definitions, 1, games[1], warmupTicks)];
        var samples = cases.Select((c, i) => Compare(c.Case, c.Tankers, games[i], RunModel(definitions, sources, c.Tankers, durationTicks), warmupTicks))
            .ToArray();
        return new(sources, samples, warmupTicks, durationTicks,
            "Clear 64x64 map; station (10,12), extractors (17,12) and (30,12), tankers start at (10+3*i,20). Other layouts require new calibration.");
    }

    /// <summary>Finds the source travel time whose one-tanker resources after the warm-up are closest to the game.</summary>
    private static EconomyOilSource Fit(EconomyDefinitions definitions, int source, long[] game, int warmupTicks)
    {
        long target = game[^1] - game[warmupTicks];
        if (target <= 0)
        {
            throw new InvalidOperationException("Calibration horizon contains no tanker delivery after the warm-up.");
        }

        int[] tankers = new int[Extractors.Length];
        tankers[source] = 1;
        long Resources(int travel)
        {
            var candidate = Enumerable.Repeat(new EconomyOilSource(OilPatch.MaximumOilContent, travel), Extractors.Length).ToArray();
            long[] model = RunModel(definitions, candidate, tankers, game.Length - 1);
            return model[^1] - model[warmupTicks];
        }
        // Resources fall with the travel time, so search the shortest time that does not exceed the game.
        int low = 1, high = game.Length;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            if (Resources(middle) > target)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }
        if (low > 1 && Math.Abs(Resources(low - 1) - target) < Math.Abs(Resources(low) - target))
        {
            low--;
        }

        return new(OilPatch.MaximumOilContent, low);
    }

    /// <summary>Records the player's earned resources after every normal game tick.</summary>
    private static long[] RunGame(int[] tankersPerSource, int durationTicks, CancellationToken cancellationToken)
    {
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 0);
        var game = LockstepGameState.CreateInitialState([player], 11);
        var map = new GameMap(64, 64);
        var station = AddBuilding(map, 84, StationX, StationY, 1);
        int index = 0;
        for (int source = 0; source < Extractors.Length; source++)
        {
            if (tankersPerSource[source] == 0)
            {
                continue;
            }

            var extractor = AddBuilding(map, 87, Extractors[source].X, Extractors[source].Y, 2 + source);
            for (int i = 0; i < tankersPerSource[source]; i++, index++)
            {
                var tanker = (Vehicle)UnitFactory.Create(UnitDefinitionCatalog.Get(48), Position(10 + index * 3, 20), 1,
                    new Guid(10 + index, 0, 0, new byte[8]), 0);
                tanker.AssignTankerShuttle(extractor.Id, station.Id);
                map.AddEntity(tanker);
            }
        }
        game.AttachGameplayMap(map);
        var income = new long[durationTicks + 1];
        for (int tick = 1; tick <= durationTicks; tick++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            game.ApplyTick(tick, []);
            income[tick] = player.EarnedResources;
        }
        return income;
    }

    /// <summary>Runs the same layout through the model transport, which assigns the tankers by itself.</summary>
    private static long[] RunModel(EconomyDefinitions definitions, EconomyOilSource[] sources, int[] tankersPerSource, int durationTicks)
    {
        var buildings = new List<EconomyBuilding> { new(1, 84, 0) };
        for (int source = 0; source < sources.Length; source++)
        {
            if (tankersPerSource[source] > 0)
            {
                buildings.Add(new(2 + source, 87, 0, source + 1));
            }
        }

        var transport = new ScheduledTransport(definitions, sources);
        transport.Synchronize(0, buildings, tankersPerSource.Sum());
        var income = new long[durationTicks + 1];
        for (int tick = 1; tick <= durationTicks; tick++)
        {
            income[tick] = income[tick - 1] + transport.AdvanceTo(tick);
        }

        return income;
    }

    /// <summary>Summarizes first payment and the resource error after the warm-up without hiding the approximation.</summary>
    private static TankerCalibrationSample Compare(string name, int[] tankers, long[] game, long[] model, int warmupTicks)
    {
        int gameFirst = Array.FindIndex(game, amount => amount > 0);
        int modelFirst = Array.FindIndex(model, amount => amount > 0);
        long gameResources = game[^1] - game[warmupTicks], modelResources = model[^1] - model[warmupTicks];
        return new(name, tankers, gameFirst > 0 ? gameFirst : null, modelFirst > 0 ? modelFirst : null, gameResources, modelResources,
            (modelResources - gameResources) / (double)Math.Max(1, gameResources));
    }

    /// <summary>Creates an operational station or a full extractor at a known position.</summary>
    private static Building AddBuilding(GameMap map, int id, int x, int y, int identity)
    {
        var definition = BuildingDefinitionCatalog.Get(id);
        var building = new Building(Position(x, y), definition.MaximumHitPoints, 1, id, definition.SpriteId);
        building.RestorePersistentState(new Guid(identity, 0, 0, new byte[8]));
        if (building.IsOilExtractor)
        {
            building.RestoreOilState(OilPatch.MaximumOilContent, true);
        }

        map.AddEntity(building);
        return building;
    }

    /// <summary>Converts tile coordinates to an exact game position.</summary>
    private static FixedVector2 Position(int x, int y) => FixedVector2.FromPixels(x * MapTile.WidthInPixels, y * MapTile.HeightInPixels);
}
