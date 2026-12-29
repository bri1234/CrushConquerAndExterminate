using System.Diagnostics;
using GameAi.EconomyModel;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.Validation;

/// <summary>Measured replay fidelity; model tanker income isolates production from transport approximation.</summary>
public sealed record EconomyReplayReport(bool Matches, int ComparedTicks, int MaximumResourceError,
    int CompletionMismatches, string[] Errors, double ElapsedMilliseconds,
    string Scope = "Full lockstep simulation with scripted commands and model tanker income; tanker travel is calibrated separately.");

/// <summary>Replays accepted commands through real game systems and checks each completion and sample.</summary>
public static class GameEconomyReplay
{
    /// <summary>Runs a clear-space one-player game with identical decision times and model tanker income.</summary>
    public static EconomyReplayReport Validate(EconomyDefinitions definitions, EconomyScenario scenario,
        EconomyResult expected, CancellationToken cancellationToken = default)
    {
        if (expected.Commands.Any(c => c.Action.Kind == EconomyActionKind.Deploy))
        {
            throw new ArgumentException("Production replay cannot reproduce deployment commands.", nameof(expected));
        }

        var stopwatch = Stopwatch.StartNew();
        var errors = new List<string>();
        int resourceError = 0, completionErrors = 0;
        var faction = ProductionDefinitionCatalog.Get(definitions.Products.Values.First(p => p.GameDefinitionId != 0).GameDefinitionId).Faction;
        var player = new PlayerProductionState(1, faction, scenario.InitialResources, scenario.MaximumTechnologyLevel);
        var state = LockstepGameState.CreateInitialState([player], 1, scenario.BuildingSpeed);
        state.AttachGameplayMap(new GameMap(128, 128));
        var buildings = new Dictionary<int, Guid>();
        var extractors = new List<EconomyBuilding>();
        int position = 0;
        foreach (var (initial, modelId) in scenario.Buildings.Select((b, i) => (b, i + 1)))
        {
            // Extractors stay model-only: the game would send its own tankers and add unscripted deliveries.
            if (initial.Source != 0)
            {
                extractors.Add(new(modelId, initial.DefinitionId, initial.Level, initial.Source));
                continue;
            }
            var definition = BuildingDefinitionCatalog.Get(initial.DefinitionId);
            var building = new Building(Position(position++), definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
            building.RestorePersistentState(Id(100000 + position));
            for (int i = 0; i < initial.Level; i++)
            {
                building.IncreaseUpgradeLevel(scenario.MaximumTechnologyLevel);
            }
            state.Map.AddEntity(building);
            buildings.Add(modelId, building.Id);
        }
        foreach (var initial in scenario.Units)
        {
            for (int i = 0; i < initial.Value; i++)
            {
                var product = definitions.Products[initial.Key];
                state.Map.AddEntity(UnitFactory.Create(UnitDefinitionCatalog.Get(product.GameDefinitionId), Position(position++), 1, Id(200000 + position), 0, product.DesignWord));
            }
        }

        var orders = new Dictionary<int, ProductionOrder>();
        var sites = new Dictionary<int, Guid>();
        var seen = new Dictionary<int, int>();
        var designs = new Dictionary<(int Producer, int Product), int>();
        var commands = expected.Commands.GroupBy(c => c.Tick).ToDictionary(g => g.Key, g => g.ToArray());
        var completions = expected.Completions.GroupBy(c => c.Tick).ToDictionary(g => g.Key, g => g.ToArray());
        var samples = expected.History.ToDictionary(s => s.Tick);
        var transport = new ScheduledTransport(definitions, scenario.Sources);
        int[] tankers = definitions.Products.Values.Where(p => p.IsTanker).Select(p => p.GameDefinitionId).ToArray();
        try
        {
            for (int tick = 1; tick <= expected.FinalTick; tick++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var command in commands.GetValueOrDefault(tick - 1) ?? [])
                {
                    var action = command.Action;
                    switch (action.Kind)
                    {
                        case EconomyActionKind.Produce:
                            var product = definitions.Products[action.ProductId];
                            Guid? site = product.IsBuilding ? Id(300000 + command.OrderId) : null;
                            ProductionOrder order;
                            if (product.DesignWord != 0)
                            {
                                var key = (action.ProducerId, product.Id);
                                if (!designs.TryGetValue(key, out int slot))
                                {
                                    slot = designs.Keys.Count(k => k.Producer == action.ProducerId);
                                    state.Production.SavePrototypeDesign(1, buildings[action.ProducerId], slot, PrototypeConfiguration.FromConfigurationWord((ushort)product.DesignWord));
                                    designs.Add(key, slot);
                                }
                                order = state.Production.StartPrototypeProduct(Id(command.OrderId), 1, buildings[action.ProducerId], slot, action.Quantity);
                            }
                            else
                            {
                                order = state.Production.StartProduct(Id(command.OrderId), 1, buildings[action.ProducerId], product.GameDefinitionId,
                                action.Quantity, product.IsBuilding ? FindPlacement(state.Map, product.GameDefinitionId) : null, site);
                            }

                            orders[command.OrderId] = order;
                            if (site is Guid id)
                            {
                                sites[command.OrderId] = id;
                            }

                            break;
                        case EconomyActionKind.Upgrade:
                        case EconomyActionKind.ResumeUpgrade:
                            orders[command.OrderId] = state.Production.StartBuildingUpgrade(Id(action.Kind == EconomyActionKind.ResumeUpgrade ? 500000 + tick : command.OrderId), 1,
                                buildings[action.ProducerId], buildings[action.TargetId]);
                            break;
                        case EconomyActionKind.PauseUpgrade:
                            state.Production.PauseBuildingUpgrade(orders[command.OrderId].Id, 1);
                            break;
                    }
                }
                state.ApplyTick(tick, []);
                transport.Synchronize(tick, TransportBuildings(state, definitions, buildings, extractors),
                    state.Map.Entities.OfType<Vehicle>().Count(v => tankers.Contains(v.DefinitionId)));
                long income = transport.AdvanceTo(tick);
                if (income > 0)
                {
                    player.AddResources(checked((int)income));
                }

                var actual = orders.Where(o => o.Value.CompletedCount > seen.GetValueOrDefault(o.Key)).SelectMany(o =>
                    Enumerable.Repeat(o.Key, o.Value.CompletedCount - seen.GetValueOrDefault(o.Key))).Order().ToArray();
                var planned = completions.GetValueOrDefault(tick) ?? [];
                if (!actual.SequenceEqual(planned.Select(c => c.OrderId).Order()))
                {
                    completionErrors++;
                }

                foreach (var order in orders)
                {
                    seen[order.Key] = order.Value.CompletedCount;
                }

                foreach (var completion in planned.Where(c => c.BuildingId is not null))
                {
                    buildings[completion.BuildingId!.Value] = sites[completion.OrderId];
                }

                if (samples.TryGetValue(tick, out var sample))
                {
                    resourceError = Math.Max(resourceError, (int)Math.Abs(player.Resources - sample.Resources));
                }
            }
        }
        catch (Exception error) when (error is not OperationCanceledException) { errors.Add(error.Message); }
        if (player.Resources != expected.Resources)
        {
            errors.Add($"Resources: model {expected.Resources}, game {player.Resources}.");
        }

        foreach (var modelBuilding in expected.Buildings.Where(b => b.SourceId == 0))
        {
            if (!buildings.TryGetValue(modelBuilding.Id, out var identity) ||
                state.Map.Entities.OfType<Building>().FirstOrDefault(b => b.Id == identity) is not { } actualBuilding)
            {
                errors.Add($"Building {modelBuilding.Id} is missing in the game replay.");
                continue;
            }
            int actualLevel = actualBuilding.UpgradeLevel;
            if (actualBuilding.DefinitionId != modelBuilding.DefinitionId || actualLevel != modelBuilding.Level)
            {
                errors.Add($"Building {modelBuilding.Id}: model {modelBuilding.DefinitionId}/{modelBuilding.Level}, " +
                    $"game {actualBuilding.DefinitionId}/{actualLevel}.");
            }
        }
        foreach (var unit in expected.Units)
        {
            var product = definitions.Products[unit.Key];
            int actual = state.Map.Entities.OfType<MobileEntity>().Count(u => u.DefinitionId == product.GameDefinitionId &&
                (product.DesignWord == 0 || u is Vehicle v && v.PrototypeConfigurationWord == product.DesignWord));
            if (actual != unit.Value.Available)
            {
                errors.Add($"Unit {unit.Key}: model {unit.Value.Available}, game {actual}.");
            }
        }
        return new(errors.Count == 0 && resourceError == 0 && completionErrors == 0,
            state.CurrentTick, resourceError, completionErrors, errors.ToArray(), stopwatch.Elapsed.TotalMilliseconds);
    }

    /// <summary>Describes the model extractors and the game's operational stations as transport endpoints.</summary>
    private static List<EconomyBuilding> TransportBuildings(LockstepGameState state, EconomyDefinitions definitions,
        Dictionary<int, Guid> buildings, List<EconomyBuilding> extractors)
    {
        var stations = state.Map.Entities.OfType<Building>().Where(b => b.State == StructureState.Operational &&
            definitions.Products.TryGetValue(b.DefinitionId, out var product) && product.GrantedUnitId is not null).ToDictionary(b => b.Id);
        return [.. extractors, .. buildings.Where(p => stations.ContainsKey(p.Value))
            .Select(p => new EconomyBuilding(p.Key, stations[p.Value].DefinitionId, stations[p.Value].UpgradeLevel))];
    }

    /// <summary>Uses well-separated build sites with enough free deployment space.</summary>
    private static FixedVector2 Position(int index) => FixedVector2.FromPixels((4 + index % 12 * 10) * MapTile.WidthInPixels,
        (4 + index / 12 * 10) * MapTile.HeightInPixels);

    /// <summary>Preserves the model order's stable numeric payment order.</summary>
    private static Guid Id(int value) => new(value, (short)value, (short)(value >> 16), 0, 0, 0, 0, 0, 0, 0, 1);

    /// <summary>Finds legal in-range clear-space construction through the game's placement rules.</summary>
    private static FixedVector2 FindPlacement(GameMap map, int definitionId)
    {
        var placement = new BuildingSystem(map);
        for (int y = 2; y < map.HeightInTiles - 4; y++)
        {
            for (int x = 2; x < map.WidthInTiles - 4; x++)
            {
                var position = FixedVector2.FromPixels(x * MapTile.WidthInPixels, y * MapTile.HeightInPixels);
                if (placement.CanPlace(definitionId, position, 1))
                {
                    return position;
                }
            }
        }

        throw new InvalidOperationException("No legal replay building site remains.");
    }
}
