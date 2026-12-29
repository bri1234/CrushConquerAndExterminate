namespace GameAi.EconomyModel;

/// <summary>Versioned, bounded observation/action features shared exactly by CPU training and inference.</summary>
public static class EconomyFeatureEncoder
{
    public const string Schema = "economy-features-4";
    public const int Count = 69;

    /// <summary>Preserves the scheduling encoder used by NN1 iterations 2 through 4.</summary>
    public const int SchedulingCount = 66;

    /// <summary>Gets the frozen first NN1 input width, retained for honest historical comparisons.</summary>
    public const int PreviousCount = 56;

    /// <summary>Gets the archived deployment input width used only for baseline comparison.</summary>
    public const int LegacyCount = 32;

    /// <summary>Encodes permitted observations without the training horizon, objective, faction IDs or future events.</summary>
    public static double[] Encode(EconomyDecisionContext context, EconomyActionCandidate candidate)
    {
        var definitions = context.Definitions;
        var tanker = definitions.Resolve("Tanker");
        var target = context.Observation.Buildings.FirstOrDefault(building => building.Id == candidate.Action?.TargetId);
        var product = target is null ? null : definitions.Products[target.DefinitionId];
        bool upgrade = candidate.Action?.Kind is EconomyActionKind.Upgrade or EconomyActionKind.ResumeUpgrade;
        bool conversion = upgrade && product?.GrantedUnitId is int granted && definitions.Products[granted].IsTanker;
        bool transportProducer = upgrade && tanker is not null && product?.Id == tanker.ProducerId;
        bool transportReady = tanker is not null && context.Observation.Buildings.Any(building =>
            building.DefinitionId == tanker.ProducerId && building.Level >= tanker.RequiredLevel) &&
            (tanker.RequiredWeaponsDefinitionId == 0 || context.Observation.Buildings.Any(building =>
                building.DefinitionId == tanker.RequiredWeaponsDefinitionId && building.Level >= tanker.RequiredWeaponsLevel));
        return [.. EncodeScheduling(context, candidate), Bit(conversion), Bit(transportProducer), Bit(transportReady)];
    }

    /// <summary>Preserves the frozen scheduling inputs without changing historical checkpoint decisions.</summary>
    private static double[] EncodeScheduling(EconomyDecisionContext context, EconomyActionCandidate candidate)
    {
        var capacity = context.Demand.Capacity;
        var definitions = context.Definitions;
        var state = context.Observation;
        var tanker = definitions.Resolve("Tanker");
        var station = definitions.Resolve("PowerStation");
        var vehicle = definitions.Resolve("ExtractorVehicle");
        long fleet = tanker is null ? 0 : EconomyGoalProgress.Measure(new EconomyUnitGoal(Guid.Empty, tanker.Id, 0), context).Covered;
        int fleetLimit = capacity.MaximumActiveSources * capacity.TankersPerSource;
        int sources = state.Sources.Count(source => source.Oil > 0 && (source.ExtractorId != 0 || source.Deploying ||
            context.PendingActions.Any(pending => pending.Intent.Action is { Kind: EconomyActionKind.Deploy } action && action.SourceId == source.Id)));
        var deadlines = context.Demand.Goals.Where(goal => goal.DeadlineTick is not null &&
            context.GetProgress(goal.Id) is { IsAvailable: true, IsComplete: false }).ToArray();
        var goal = context.Demand.Goals.FirstOrDefault(goal => goal.Id == candidate.GoalId);
        var progress = goal is null ? null : context.GetProgress(goal.Id);
        bool direct = candidate.Action is { Kind: EconomyActionKind.Produce } production && goal switch
        {
            EconomyUnitGoal unit => production.ProductId == unit.ProductId,
            EconomyBuildingGoal building => production.ProductId == building.ProductId,
            _ => false,
        };
        double[] scheduling =
        [
            capacity.MaximumActiveSources == 0 ? 0 : Clamp((double)sources / capacity.MaximumActiveSources),
            fleetLimit == 0 ? 0 : Clamp((double)fleet / fleetLimit),
            Clamp(Math.Max(0, fleetLimit - fleet) / 16.0),
            BudgetFraction(context, tanker), BudgetFraction(context, station), BudgetFraction(context, vehicle),
            deadlines.Length == 0 ? 0 : Math.Clamp((double)(deadlines.Min(goal => goal.DeadlineTick!.Value) - state.Tick) /
                definitions.TicksPerSecond / 600, -1, 1),
            Bit(deadlines.Length > 0), Bit(direct), progress is null ? 0 : Fraction(progress.Current, progress.Target),
        ];
        return [.. EncodePrevious(context, candidate), .. scheduling];
    }

    /// <summary>Uses exactly the feature semantics declared by a frozen model, without relabelling its weights.</summary>
    public static double[] Encode(EconomyDecisionContext context, EconomyActionCandidate candidate, int featureCount,
        bool maskUpgradeContext = false)
    {
        double[] features = featureCount switch
        {
            Count => Encode(context, candidate),
            SchedulingCount => EncodeScheduling(context, candidate),
            PreviousCount => EncodePrevious(context, candidate),
            LegacyCount => EncodeLegacy(context, candidate),
            _ => throw new ArgumentOutOfRangeException(nameof(featureCount)),
        };
        if (maskUpgradeContext)
        {
            if (featureCount != Count) throw new ArgumentException("Ablation requires the current encoder.", nameof(featureCount));
            Array.Clear(features, SchedulingCount, Count - SchedulingCount);
        }
        return features;
    }

    /// <summary>Preserves the first NN1 encoder for comparisons with its unmodified frozen checkpoints.</summary>
    private static double[] EncodePrevious(EconomyDecisionContext context, EconomyActionCandidate candidate)
    {
        var state = context.Observation;
        var metrics = state.Metrics;
        var capacity = context.Demand.Capacity;
        var action = candidate.Action;
        var product = action is { ProductId: > 0 } ? context.Definitions.Products[action.ProductId] : null;
        var goal = context.Demand.Goals.FirstOrDefault(goal => goal.Id == candidate.GoalId);
        var progress = goal is null ? null : context.GetProgress(goal.Id);
        var source = state.Sources.FirstOrDefault(source => source.Id == action?.SourceId);
        var producers = product is null ? [] : state.Buildings.Where(building => building.DefinitionId == product.ProducerId).ToArray();
        var active = state.Sources.Where(source => source.ExtractorId != 0 && source.Oil > 0).ToArray();
        double totalTarget = context.Demand.Goals.Sum(goal => (double)context.GetProgress(goal.Id).Target);
        double missing = context.Demand.Goals.Sum(goal => (double)context.GetProgress(goal.Id).Uncovered);
        double[] extra =
        [
            Clamp(metrics.IncomePerSecond / 50), Clamp(metrics.SpendingPerSecond / 50),
            capacity.DesiredIncomePerSecond <= 0 ? 0 : Clamp(metrics.IncomePerSecond / capacity.DesiredIncomePerSecond),
            Clamp(capacity.DesiredIncomePerSecond / 50), Clamp(metrics.BlockedTankerFraction), Clamp(metrics.VisibleThreats / 20.0),
            Amount(totalTarget), Amount(missing), Clamp((double)(product?.DurationTicks ?? 0) / context.Definitions.TicksPerSecond / 120),
            Clamp(producers.Length / 4.0), Clamp(state.Orders.Where(order => order.ProducerId == action?.ProducerId).Sum(order => (double)order.RemainingCount) / 20),
            producers.Length == 0 ? 0 : (double)producers.Count(building => state.Orders.Any(order => order.ProducerId == building.Id)) / producers.Length,
            active.Length == 0 ? 0 : Clamp(active.Average(source => source.TravelTicks) / context.Definitions.TicksPerSecond / 30),
            Clamp((double)(source?.TravelTicks ?? 0) / context.Definitions.TicksPerSecond / 30),
            source is null ? 0 : Clamp(Math.Log(1 + (double)source.Oil) / Math.Log(1000001)),
            capacity.MaximumActiveSources / 4.0, capacity.TankersPerSource / 4.0,
            capacity.EconomicUpgradeLevel / 5.0, capacity.MaximumProducersPerType / 4.0,
            Amount(progress?.Target ?? 0), Clamp((product?.RequiredLevel ?? 0) / 5.0),
            Clamp((product?.RequiredWeaponsLevel ?? 0) / 5.0), Clamp(metrics.LoadedTankerFraction),
            Clamp(metrics.CompletedUnitsPerSecond),
        ];
        return [.. EncodeLegacy(context, candidate), .. extra];
    }

    /// <summary>Preserves archived feature semantics for explicit comparison of the deployed baseline.</summary>
    internal static double[] EncodeLegacy(EconomyDecisionContext context, EconomyActionCandidate candidate)
    {
        var state = context.Observation;
        var definitions = context.Definitions;
        var action = candidate.Action;
        var product = action is { ProductId: > 0 } ? definitions.Products[action.ProductId] : null;
        var goal = context.Demand.Goals.FirstOrDefault(goal => goal.Id == candidate.GoalId);
        var progress = goal is null ? null : context.GetProgress(goal.Id);
        var producer = state.Buildings.FirstOrDefault(building => building.Id == action?.ProducerId);
        var target = state.Buildings.FirstOrDefault(building => building.Id == action?.TargetId);
        long cost = action?.Kind switch
        {
            EconomyActionKind.Produce => (long)product!.Cost * action.Quantity,
            EconomyActionKind.Upgrade => definitions.Upgrades[producer!.Level].Cost,
            _ => 0,
        };
        double current = 0, covered = 0, urgent = 0;
        foreach (var demand in context.Demand.Goals)
        {
            var measured = context.GetProgress(demand.Id);
            current += measured.IsAvailable ? Fraction(measured.Current, measured.Target) : 0;
            covered += measured.IsAvailable ? Fraction(measured.Covered, measured.Target) : 0;
            urgent += demand.Priority == EconomyGoalPriority.Urgent && !measured.IsComplete ? 1 : 0;
        }

        int goals = Math.Max(1, context.Demand.Goals.Count);
        var stations = state.Buildings.Where(building => definitions.Products[building.DefinitionId].GrantedUnitId is not null).ToArray();
        int technology = Math.Max(1, context.Rules.MaximumTechnologyLevel);
        double[] features =
        [
            Money(state.Resources), Money(context.SpendableResources), Money(context.CommittedResources), Money(context.Constraints.ResourceReserve),
            Clamp((double)state.Tick / definitions.TicksPerSecond / 1200), current / goals, covered / goals, urgent / goals,
            Clamp(state.Sources.Count(source => source.Oil > 0 && (source.ExtractorId != 0 || source.Deploying)) / 4.0),
            Clamp(state.Sources.Count(source => source.Oil > 0 && source.ExtractorId == 0 && !source.Deploying &&
                context.Constraints.AllowedExpansionSourceIds.Contains(source.Id)) / 4.0),
            Clamp(Math.Log(1 + state.Sources.Sum(source => (double)source.Oil)) / Math.Log(1000001)),
            Clamp(state.Units.Where(pair => definitions.Products[pair.Key].IsTanker).Sum(pair => (double)pair.Value.Available) / 12),
            Clamp(state.Orders.Sum(order => (double)order.RemainingCount) / 100),
            stations.Length == 0 ? 0 : stations.Average(building => (double)building.Level) / technology,
            Bit(action is null), Bit(action?.Kind == EconomyActionKind.Produce), Bit(action?.Kind == EconomyActionKind.Deploy),
            Bit(action?.Kind is EconomyActionKind.Upgrade or EconomyActionKind.ResumeUpgrade), Bit(cost == 0),
            Bit(goal is not null), Bit(goal?.Priority == EconomyGoalPriority.Urgent),
            progress is null ? 0 : Fraction(progress.Uncovered, progress.Target),
            goal?.DeadlineTick is int deadline ? Math.Clamp((double)(deadline - state.Tick) / definitions.TicksPerSecond / 600, -1, 1) : 0,
            Bit(goal?.DeadlineTick is not null), Bit(product?.IsBuilding == true), Bit(product?.IsTanker == true),
            Bit(product?.IsExtractor == true || product is { DeploymentTarget: > 0 } && definitions.Products[product.DeploymentTarget].IsExtractor),
            Bit(product?.GrantedUnitId is int granted && definitions.Products[granted].IsTanker), Bit(product?.IsResearch == true),
            Money(cost), Clamp((double)cost / Math.Max(1, context.SpendableResources)),
            (double)(target?.Level ?? producer?.Level ?? 0) / technology,
        ];
        return features;
    }

    /// <summary>Encodes absolute requested totals independently of scenario and faction.</summary>
    private static double Amount(double value) => Clamp(Math.Log(1 + value) / Math.Log(1001));

    /// <summary>Exposes present purchasing power for infrastructure even when it is absent from the affordable shortlist.</summary>
    private static double BudgetFraction(EconomyDecisionContext context, EconomyProduct? product) =>
        product is null ? 0 : product.Cost == 0 ? 1 : Clamp((double)context.SpendableResources / product.Cost);

    /// <summary>Normalizes monetary values logarithmically to remain bounded for long episodes.</summary>
    private static double Money(long value) => Clamp(Math.Log(1 + (double)value) / Math.Log(10001));

    /// <summary>Measures desired-total progress without rewarding surplus.</summary>
    private static double Fraction(long value, long target) => target == 0 ? 1 : Clamp((double)value / target);

    /// <summary>Maps a flag to its network representation.</summary>
    private static double Bit(bool value) => value ? 1 : 0;

    /// <summary>Bounds nonnegative features independently of training data statistics.</summary>
    private static double Clamp(double value) => Math.Clamp(value, 0, 1);
}
