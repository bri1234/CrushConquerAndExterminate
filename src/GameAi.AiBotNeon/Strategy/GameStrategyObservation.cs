using GameAi.AiBotNeon.Exploration;
using System.Collections.Frozen;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Captures player knowledge, recent own losses and decaying enemy contacts for one player.</summary>
/// <remarks>No borrowed world view or live query is retained. Rates are inferred by the shared economy observer.</remarks>
public sealed partial class GameStrategyObservation(EnemyKnowledge? knowledge = null)
{
    /// <summary>The economic adapter's local expansion radius, measured from the operational headquarters.</summary>
    public const int ExpansionRadiusInTiles = 24;
    private const int ContactMemorySeconds = 60;
    private const int LossMemorySeconds = 30;
    private readonly GameEconomyObservation _economy = new();
    private readonly Dictionary<Guid, EnemyContact> _contacts = [];
    private readonly HashSet<int> _establishedBuildings = [];
    private readonly Queue<(int Tick, bool Building)> _recentLosses = [];
    private HashSet<Guid> _ownCombatUnits = [];
    private HashSet<Guid> _ownBuildings = [];
    private bool _wasEconomyEstablished;

    /// <summary>Captures a detached strategy snapshot without revealing future scenarios or hidden entities.</summary>
    public StrategyObservation Capture(AiWorldView world, EconomyDefinitions definitions,
        StrategyKind? activeStrategy = null, int strategySinceTick = 0, long resourceReserve = 0)
    {
        EconomyObservation economy = _economy.Capture(world, definitions);
        TrackLosses(world, definitions);
        RememberEnemies(world);

        var structures = world.OwnStructureObservations.Where(structure =>
            structure.State is StructureState.Operational or StructureState.Constructing or StructureState.Transforming).ToArray();
        var present = structures.GroupBy(structure => structure.DefinitionId).ToDictionary(group => group.Key, group => group.Count());
        var expected = new Dictionary<int, int>(present);
        foreach (var order in world.OwnOrders.Where(order => order.Kind != ProductionOrderKind.BuildingUpgrade))
        {
            if (definitions.Products.GetValueOrDefault(order.DefinitionId) is { IsBuilding: true } &&
                !structures.Any(structure => structure.Id == order.TargetEntityId))
            {
                expected[order.DefinitionId] = expected.GetValueOrDefault(order.DefinitionId) + order.RemainingCount;
            }
        }
        foreach (var pair in economy.Units)
        {
            int target = definitions.Products[pair.Key].DeploymentTarget;
            if (target != 0)
            {
                expected[target] = expected.GetValueOrDefault(target) + pair.Value.Available;
            }
        }
        foreach (var order in economy.Orders.Where(order => order.UpgradeTargetId is null))
        {
            int target = definitions.Products[order.ProductId].DeploymentTarget;
            if (target != 0)
            {
                expected[target] = expected.GetValueOrDefault(target) + order.RemainingCount;
            }
        }

        foreach (var building in economy.Buildings)
        {
            _establishedBuildings.Add(building.DefinitionId);
        }
        var missing = _establishedBuildings.Where(id => economy.Buildings.All(building => building.DefinitionId != id))
            .Order().ToArray();
        var sources = CaptureSources(world, definitions, economy);
        long outstanding = world.OwnOrders.Sum(order => order.RemainingCount == 0 ? 0 :
            (long)order.RemainingCost + (long)(order.RemainingCount - 1) * order.TotalCost);
        var bases = structures.Where(structure => structure.State == StructureState.Operational &&
            definitions.Products.GetValueOrDefault(structure.DefinitionId) is { } product &&
            (product.IsExtractor || product.GrantedUnitId is not null || product.Id == definitions.Roles[BuildOrderRoles.Headquarters])).ToArray();
        double visibleStrength = 0;
        double rememberedStrength = 0;
        double nearbyThreat = 0;
        foreach (var contact in _contacts.Values)
        {
            double confidence = Confidence(contact, world.CurrentTick);
            if (contact.SeenTick == world.CurrentTick)
            {
                visibleStrength += confidence;
            }
            else
            {
                rememberedStrength += confidence;
            }
            if (bases.Any(building => GameEconomyGeometry.DistanceInTiles(building.Position, contact.Position) <= 24))
            {
                nearbyThreat += confidence;
            }
        }

        var observation = new StrategyObservation(economy, present.ToFrozenDictionary(), expected.ToFrozenDictionary(),
            Array.AsReadOnly(sources), Array.AsReadOnly(missing), world.MaximumTechnologyLevel, _wasEconomyEstablished,
            _recentLosses.Count(loss => !loss.Building), _recentLosses.Count(loss => loss.Building),
            world.Kills, world.Losses, visibleStrength, rememberedStrength, nearbyThreat, outstanding)
        {
            ActiveStrategy = activeStrategy,
            StrategySinceTick = strategySinceTick,
            ResourceReserve = resourceReserve,
            EnemyAircraft = world.VisibleEnemyUnitObservations.Count(unit => unit.IsAirborne),
            EnemyVehicles = world.VisibleEnemyUnitObservations.Count(unit => unit.Kind == ProductionProductKind.Vehicle &&
                Composition.ArmyCapabilities.IsCombatUnit(unit.DefinitionId)),
            EnemyAirDefenses = world.VisibleEnemyUnitObservations.Cast<IAiObservation>().Concat(world.VisibleEnemyStructureObservations)
                .Count(entity => Combat.CombatStrength.Definition(entity)?.WeaponIds.Select(GameCoreLib.Combat.WeaponCatalog.Get)
                    .Any(weapon => weapon.Flags.HasFlag(GameCoreLib.Combat.WeaponFlags.CanTargetAir) ||
                        weapon.Flags.HasFlag(GameCoreLib.Combat.WeaponFlags.AirTargetsOnly)) == true),
            DamagedVehicles = world.OwnUnitObservations.Count(unit => unit.Kind == ProductionProductKind.Vehicle &&
                !unit.IsOilTanker && Composition.ArmyCapabilities.IsCombatUnit(unit.DefinitionId) && unit.HitPoints * 4L < unit.MaximumHitPoints * 3L),
        };
        _wasEconomyEstablished |= observation.HasIncomeChain(definitions);
        return observation with { WasEconomyEstablished = _wasEconomyEstablished };
    }

    /// <summary>Tracks missing own combat units and infrastructure; deployment vehicles and enemy contacts are excluded.</summary>
    private void TrackLosses(AiWorldView world, EconomyDefinitions definitions)
    {
        var combatUnits = world.OwnUnitObservations.Where(unit =>
            GameEconomyObservation.Product(definitions, unit.DefinitionId, unit.PrototypeConfigurationWord) is
                { IsTanker: false, DeploymentTarget: 0 }).Select(unit => unit.Id).ToHashSet();
        var buildings = world.OwnStructureObservations.Where(building =>
            building.State is StructureState.Operational or StructureState.Constructing or StructureState.Transforming)
            .Select(building => building.Id).ToHashSet();
        foreach (Guid id in _ownCombatUnits)
        {
            if (!combatUnits.Contains(id))
            {
                _recentLosses.Enqueue((world.CurrentTick, false));
            }
        }
        foreach (Guid id in _ownBuildings)
        {
            if (!buildings.Contains(id))
            {
                _recentLosses.Enqueue((world.CurrentTick, true));
            }
        }
        _ownCombatUnits = combatUnits;
        _ownBuildings = buildings;
        while (_recentLosses.TryPeek(out var loss) && world.CurrentTick - loss.Tick >= LossMemorySeconds * GameRules.TicksPerSecond)
        {
            _recentLosses.Dequeue();
        }
    }

    /// <summary>Updates only permitted contacts, forgetting witnessed deaths, stale sightings and disproven positions.</summary>
    private void RememberEnemies(AiWorldView world)
    {
        if (knowledge is not null)
        {
            knowledge.Observe(world);
            _contacts.Clear();
            foreach (var contact in knowledge.Contacts.Where(contact => contact.Power > 0))
                _contacts[contact.Id] = new(contact.Position, contact.SeenTick);
            return;
        }
        var visible = new HashSet<Guid>();
        foreach (var unit in world.VisibleEnemyUnitObservations)
        {
            if (unit.IsOilTanker || AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId) ||
                AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId))
            {
                continue;
            }
            visible.Add(unit.Id);
            _contacts[unit.Id] = new(unit.Position, world.CurrentTick);
        }
        foreach (var building in world.VisibleEnemyStructureObservations)
        {
            if (building.State != StructureState.Operational ||
                !ProductionDefinitionCatalog.TryGet(building.DefinitionId, out var product) || product.Kind != ProductionProductKind.Tower)
            {
                continue;
            }
            visible.Add(building.Id);
            _contacts[building.Id] = new(building.Position, world.CurrentTick);
        }

        foreach (var pair in _contacts.ToArray())
        {
            var tile = AiGeometry.GetTile(pair.Value.Position);
            bool disproven = !visible.Contains(pair.Key) && world.MapView.IsInside(tile.X, tile.Y) &&
                world.MapView.GetVisibility(tile.X, tile.Y) == FogOfWarTileState.Visible;
            if (world.ObservedDestroyedEntityIds.Contains(pair.Key) || disproven || Confidence(pair.Value, world.CurrentTick) <= 0)
            {
                _contacts.Remove(pair.Key);
            }
        }
    }

    /// <summary>Allows nearby visible extraction when the patch and its local area have no observed pressure.</summary>
    private StrategyOilSource[] CaptureSources(AiWorldView world, EconomyDefinitions definitions, EconomyObservation economy)
    {
        var headquarters = world.OwnStructureObservations.FirstOrDefault(building =>
            building.DefinitionId == definitions.Roles[BuildOrderRoles.Headquarters] && building.State == StructureState.Operational);
        var sources = new List<StrategyOilSource>();
        foreach (var source in world.VisibleOilPatchObservations)
        {
            var extractor = world.OwnStructureObservations.FirstOrDefault(building =>
                building.DefinitionId == definitions.Roles[BuildOrderRoles.OilExtractor] &&
                building.State == StructureState.Operational && GameEconomyGeometry.SameTile(building.Position, source.Position));
            int remainingOil = extractor?.OilContent ?? source.OilContent;
            bool usable = !source.IsBurning && remainingOil > 0;
            bool nearby = headquarters is not null &&
                GameEconomyGeometry.DistanceInTiles(headquarters.Position, source.Position) <= ExpansionRadiusInTiles;
            bool threatened = _contacts.Values.Any(contact => Confidence(contact, world.CurrentTick) >= 0.25 &&
                GameEconomyGeometry.DistanceInTiles(contact.Position, source.Position) <= 12);
            int travel = economy.Sources.FirstOrDefault(candidate => candidate.Id == _economy.Identify(source.Id))?.TravelTicks ?? 0;
            sources.Add(new(source.Id, usable ? remainingOil : 0, travel, extractor is not null,
                usable && nearby && !threatened && (!source.IsOccupied || extractor is not null)));
        }
        return sources.ToArray();
    }

    /// <summary>Decays remembered strength linearly over one minute.</summary>
    private static double Confidence(EnemyContact contact, int tick) =>
        Math.Clamp(1.0 - (double)(tick - contact.SeenTick) / (ContactMemorySeconds * GameRules.TicksPerSecond), 0, 1);

    /// <summary>Stores an observed position and time without retaining an entity or world view.</summary>
    private sealed record EnemyContact(FixedVector2 Position, int SeenTick);
}
