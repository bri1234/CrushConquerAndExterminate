using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameAi.EconomyModel.Game;

/// <summary>Copies permitted player observations and maps runtime identities to stable episode-local integers.</summary>
/// <remarks>Unit counters describe currently available units; production provenance is not reconstructed.</remarks>
public sealed partial class GameEconomyObservation
{
    private readonly Dictionary<Guid, int> _ids = [];
    private readonly Dictionary<int, Guid> _entities = [];
    private readonly GameEconomyRateTracker _rates = new();

    /// <summary>Returns an existing numeric identity or assigns one without relying on GUID ordering.</summary>
    public int Identify(Guid entityId)
    {
        if (!_ids.TryGetValue(entityId, out int id))
        {
            id = _ids.Count + 1;
            _ids.Add(entityId, id);
            _entities.Add(id, entityId);
        }
        return id;
    }

    /// <summary>Resolves a previously observed numeric identity.</summary>
    public Guid EntityId(int id) => _entities.GetValueOrDefault(id);

    /// <summary>Matches ordinary products or a catalogued prototype configuration.</summary>
    public static EconomyProduct? Product(EconomyDefinitions definitions, int definitionId, int designWord = 0) =>
        definitions.Products.Values.FirstOrDefault(product => product.GameDefinitionId == definitionId && product.DesignWord == designWord);

    /// <summary>Captures operational buildings, current unit totals, outstanding queues and visible oil sources.</summary>
    public EconomyObservation Capture(AiWorldView world, EconomyDefinitions definitions)
    {
        var buildings = new List<EconomyBuilding>();
        foreach (var structure in world.OwnStructureObservations)
        {
            Identify(structure.Id);
            if (structure.State != StructureState.Operational || !definitions.Products.ContainsKey(structure.DefinitionId))
            {
                continue;
            }
            var patch = world.VisibleOilPatchObservations.FirstOrDefault(source => GameEconomyGeometry.SameTile(source.Position, structure.Position));
            buildings.Add(new(Identify(structure.Id), structure.DefinitionId, structure.UpgradeLevel,
                definitions.Products[structure.DefinitionId].IsExtractor && patch is not null ? Identify(patch.Id) : 0));
        }
        var units = new Dictionary<int, EconomyUnitCount>();
        foreach (var unit in world.OwnUnitObservations)
        {
            Identify(unit.Id);
            if (Product(definitions, unit.DefinitionId, unit.PrototypeConfigurationWord) is { } product)
            {
                units[product.Id] = new(Initial: units.GetValueOrDefault(product.Id)?.Available + 1 ?? 1);
            }
        }
        var orders = new List<EconomyOrderView>();
        foreach (var order in world.OwnOrders)
        {
            var product = order.Kind == ProductionOrderKind.BuildingUpgrade
                ? definitions.Products.GetValueOrDefault(order.DefinitionId)
                : Product(definitions, order.DefinitionId, order.PrototypeConfigurationWord);
            if (product is null || order.RemainingCount == 0)
            {
                continue;
            }
            int? target = order.Kind == ProductionOrderKind.BuildingUpgrade && order.TargetEntityId is Guid targetId
                ? Identify(targetId) : null;
            if (target is not null && !buildings.Any(building => building.Id == target))
            {
                continue;
            }
            orders.Add(new(Identify(order.Id), Identify(order.ProducerEntityId), product.Id,
                order.RemainingCount, order.RemainingCost, 0, target, order.IsPaused));
        }
        var sources = new List<EconomySourceObservation>();
        var station = world.OwnStructureObservations.FirstOrDefault(structure =>
            definitions.Products.TryGetValue(structure.DefinitionId, out var product) && product.GrantedUnitId is not null);
        foreach (var source in world.VisibleOilPatchObservations)
        {
            var extractor = buildings.FirstOrDefault(building => building.SourceId == Identify(source.Id));
            bool deploying = world.OwnUnitObservations.Any(unit => unit.PendingActionKind == UnitActionKind.DeployOilExtractor &&
                unit.TargetEntityId == source.Id) || world.OwnStructureObservations.Any(structure =>
                GameEconomyGeometry.SameTile(structure.Position, source.Position) && structure.State != StructureState.Operational);
            int travel = station is null ? 0 : TankerTravel.TicksForDistance(
                GameEconomyGeometry.DistanceInTiles(station.Position, source.Position));
            int tankers = world.OwnUnitObservations.Count(unit => unit.IsOilTanker && unit.TankerOilExtractorId == EntityId(extractor?.Id ?? 0));
            // Once deployed, the rig owns the remaining stock; the patch retains its pre-deployment value.
            var rig = world.OwnStructureObservations.FirstOrDefault(structure => structure.Id == EntityId(extractor?.Id ?? 0));
            sources.Add(new(Identify(source.Id), rig?.OilContent ?? source.OilContent, travel, extractor?.Id ?? 0, deploying, tankers));
        }
        return new(world.CurrentTick, world.Resources, buildings, units, orders, sources)
        {
            Metrics = _rates.Capture(world, definitions),
        };
    }
}
