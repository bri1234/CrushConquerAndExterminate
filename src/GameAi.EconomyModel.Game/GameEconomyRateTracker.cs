using GameCoreLib.Ai;

namespace GameAi.EconomyModel.Game;

/// <summary>Estimates one player's past-only rates from resource balances and visible own payments, with a sixty-second smoothing window.</summary>
internal sealed partial class GameEconomyRateTracker
{
    private int? _tick;
    private Dictionary<Guid, PaymentState> _orders = [];
    private long _resources;
    private int _units;
    private EconomyOperatingMetrics _metrics = new();

    /// <summary>Updates throughput only for a later tick; repeated snapshots do not discard measured rates.</summary>
    public EconomyOperatingMetrics Capture(AiWorldView world, EconomyDefinitions definitions)
    {
        int units = world.OwnUnitObservations.Count(unit => !unit.IsOilTanker &&
            GameEconomyObservation.Product(definitions, unit.DefinitionId, unit.PrototypeConfigurationWord) is { DeploymentTarget: 0 });
        if (_tick is int previous && world.CurrentTick > previous)
        {
            double seconds = (double)(world.CurrentTick - previous) / definitions.TicksPerSecond;
            double alpha = 1 - Math.Exp(-seconds / 60);
            long spent = PaidSinceLastObservation(world);
            long earned = Math.Max(0, world.Resources - _resources + spent);
            _metrics = _metrics with
            {
                IncomePerSecond = Smooth(_metrics.IncomePerSecond, earned / seconds, alpha),
                SpendingPerSecond = Smooth(_metrics.SpendingPerSecond, spent / seconds, alpha),
                CompletedUnitsPerSecond = Smooth(_metrics.CompletedUnitsPerSecond, Math.Max(0, units - _units) / seconds, alpha),
            };
        }
        _tick = world.CurrentTick;
        _orders = world.OwnOrders.ToDictionary(order => order.Id, order => new PaymentState(
            Outstanding(order), order.RemainingCount + order.CompletedCount, order.ProducerEntityId, order.TargetEntityId));
        _resources = world.Resources;
        _units = units;
        var tankers = world.OwnUnitObservations.Where(unit => unit.IsOilTanker).ToArray();
        var home = world.OwnStructureObservations.FirstOrDefault(building =>
            building.DefinitionId == definitions.Resolve("Headquarters")?.Id)?.Position;
        int threats = home is null ? 0 : world.VisibleEnemyUnitObservations.Count(unit =>
            GameEconomyGeometry.DistanceInTiles(home.Value, unit.Position) <= 24) +
            world.VisibleEnemyStructureObservations.Count(building => GameEconomyGeometry.DistanceInTiles(home.Value, building.Position) <= 24);
        _metrics = _metrics with
        {
            BlockedTankerFraction = tankers.Length == 0 ? 0 : (double)tankers.Count(unit => unit.BlockedMovementTicks >= definitions.TicksPerSecond * 5) / tankers.Length,
            LoadedTankerFraction = tankers.Length == 0 ? 0 : (double)tankers.Count(unit => unit.TankContent > 0) / tankers.Length,
            VisibleThreats = threats,
        };
        return _metrics;
    }

    /// <summary>Infers payments from permitted order progress; losses of a producer or upgrade target are not counted as payments.</summary>
    private long PaidSinceLastObservation(AiWorldView world)
    {
        long paid = 0;
        foreach (var order in world.OwnOrders)
        {
            long total = (long)(order.RemainingCount + order.CompletedCount) * order.TotalCost;
            if (_orders.TryGetValue(order.Id, out var previous))
            {
                long added = Math.Max(0, order.RemainingCount + order.CompletedCount - previous.Copies) * (long)order.TotalCost;
                paid += Math.Max(0, previous.Outstanding + added - Outstanding(order));
            }
            else
            {
                paid += Math.Max(0, total - Outstanding(order));
            }
        }
        foreach (var (id, previous) in _orders)
        {
            if (!world.OwnOrders.Any(order => order.Id == id) &&
                world.OwnStructureObservations.Any(building => building.Id == previous.Producer) &&
                (previous.Target is null || world.OwnStructureObservations.Any(building => building.Id == previous.Target)))
            {
                paid += previous.Outstanding;
            }
        }
        return paid;
    }

    /// <summary>Includes all future copies of a queue as well as the current unpaid copy.</summary>
    private static long Outstanding(AiProductionOrderObservation order) => order.RemainingCost +
        Math.Max(0, order.RemainingCount - 1L) * order.TotalCost;

    /// <summary>Retains only detached payment counters and identities from the preceding decision.</summary>
    private sealed record PaymentState(long Outstanding, int Copies, Guid Producer, Guid? Target);

    /// <summary>Applies a continuous-time exponential update without frame-rate dependence.</summary>
    private static double Smooth(double previous, double current, double alpha) => previous + alpha * (current - previous);
}
