using GameAi.BuildOrder;
using System.Diagnostics;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;

namespace GameAi.EconomyModel.Game;

/// <summary>Evaluates real production, automatic tanker travel, placement and deployment; never injects model income.</summary>
public sealed class EconomyHeadlessEvaluator(EconomyHeadlessPlayerAiFactory factory)
{
    /// <summary>Runs one learner against a passive distant opponent with a fixed tick limit and economic objective.</summary>
    public EconomyHeadlessEvaluation Evaluate(EconomyHeadlessEpisode episode, EconomyDefinitions definitions,
        NeuralEconomyModel? model = null, List<EconomyImitationSample>? demonstrations = null,
        CancellationToken cancellationToken = default, bool captureTimeline = false,
        Func<AiPlayerSetup, IEconomyHeadlessPlayerAi>? playerFactory = null, IMatchObserver? observer = null,
        List<EconomyImitationSample>? corrections = null)
    {
        episode.Validate();
        foreach (var phase in episode.DemandPhases)
        {
            phase.CreateDemand(definitions, null);
        }
        foreach (var loss in episode.Disruptions)
        {
            if (definitions.Resolve(loss.Role) is null)
            {
                throw new ArgumentException($"Unknown disruption role: {loss.Role}");
            }
        }
        if (model is not null && demonstrations is not null)
        {
            throw new ArgumentException("Demonstrations may only be collected from the reference.");
        }
        if (corrections is not null && (model is null || model.FeatureCount != EconomyFeatureEncoder.Count || playerFactory is not null))
        {
            throw new ArgumentException("Teacher corrections require the ordinary economic neural actor.");
        }
        var timer = Stopwatch.StartNew();
        string configuration = factory.Add(definitions, episode, model, demonstrations, playerFactory, corrections);
        HeadlessMatch match;
        try
        {
            match = HeadlessMatch.Create(new HeadlessMatchSetup(episode.CreateLevel(),
            [
                new HeadlessPlayerSetup(1, episode.Faction, 1, aiSelection: new PlayerAiSelection(factory.Id, configuration)),
                new HeadlessPlayerSetup(2, episode.Faction, 2),
            ])
            {
                MapName = episode.Name, RandomSeed = episode.Seed, Resources = episode.Resources,
                MaximumTechLevel = 5, StartingForce = episode.StartingForce,
                StartPositionIndices = new Dictionary<int, int> { [1] = episode.ReverseStart ? 1 : 0, [2] = episode.ReverseStart ? 0 : 1 },
                FogOfWarMode = episode.FogOfWar, OilDeposits = episode.OilDeposits,
                InitialOilContents = episode.InitialOilContents(),
            }, observer);
        }
        finally
        {
            factory.Remove(configuration);
        }
        var bot = (IEconomyHeadlessPlayerAi)match.ComputerPlayers.Single();
        var timeline = new List<EconomyHeadlessTimelineSample>();
        var player = match.State.Production.Players[1];
        double integral = 0, incomeIntegral = 0, stalls = 0, idleCash = 0;
        double deadlineTotal = 0;
        int deadlines = 0, lossesApplied = 0;
        int? firstIncome = null;
        var recovery = new EconomyHeadlessRecovery();
        var issues = new List<EconomyHeadlessExecutionIssue>();
        var rejectedIntents = new HashSet<Guid>();
        int sampledTick = 0;
        long sampledIncome = player.EarnedResources;
        var measured = Measure();
        if (captureTimeline)
        {
            timeline.Add(measured);
        }
        while (!match.IsComplete && match.CurrentTick < episode.MaximumTicks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // This is a scripted scenario intervention, outside the policy and applied to real game entities.
            foreach (var loss in episode.Disruptions.Where(loss => loss.Tick == match.CurrentTick + 1))
            {
                var product = definitions.Resolve(loss.Role)!;
                var targets = match.State.Map.Entities.OfType<DamageableEntity>().Where(entity =>
                    entity.OwnerId == 1 && !entity.IsDestroyed && Matches(entity, product)).Take(loss.Count).ToArray();
                var existingIds = match.State.Map.Entities.OfType<DamageableEntity>().Where(entity =>
                    entity.OwnerId == 1 && !entity.IsDestroyed && Matches(entity, product)).Select(entity => entity.Id).ToArray();
                var damage = new DamageResolver(match.State.Map, match.State.Production.Players, match.State.Match);
                foreach (var target in targets)
                {
                    // Direct hit-point mutation bypasses structure destruction, leaving a dead unique
                    // research building in its count slot forever. Use the real damage lifecycle.
                    damage.Apply(target, int.MaxValue);
                    if (target.IsDestroyed)
                    {
                        lossesApplied++;
                    }
                }
                recovery.Add(loss, targets.Where(target => target.IsDestroyed).ToArray(), product, existingIds);
            }
            match.AdvanceTick();
            if (bot.LastContext is { } context)
            {
                foreach (var feedback in context.Feedback.Where(feedback => feedback.Status == EconomyActionStatus.Rejected &&
                    rejectedIntents.Add(feedback.IntentId)))
                {
                    issues.Add(new(context.Observation.Tick, feedback.Reason ?? "Unspecified execution failure."));
                }
            }
            if (episode.Disruptions.Count > 0 || episode.InitialPrimaryOil is not null)
            {
                recovery.Observe(match, definitions);
            }
            if (firstIncome is null && player.EarnedResources > 0)
            {
                firstIncome = match.CurrentTick;
            }
            var phase = episode.PhaseAt(match.CurrentTick);
            foreach (var goal in phase.Goals.Where(goal => goal.DeadlineAfterTicks is int delay && phase.Tick + delay == match.CurrentTick))
            {
                deadlineTotal += Progress(goal);
                deadlines++;
            }
            bool phaseChanged = phase.Tick != measured.PhaseTick;
            if (match.CurrentTick % episode.DecisionIntervalTicks == 0 || phaseChanged || match.CurrentTick == episode.MaximumTicks || match.IsComplete)
            {
                int elapsed = match.CurrentTick - sampledTick;
                integral += measured.Fulfillment * elapsed;
                var oldPhase = episode.PhaseAt(sampledTick);
                double desiredIncome = oldPhase.Capacity?.DesiredIncomePerSecond ?? 0;
                if (desiredIncome > 0)
                {
                    double expected = desiredIncome * elapsed / definitions.TicksPerSecond;
                    incomeIntegral += Math.Min(1, (player.EarnedResources - sampledIncome) / Math.Max(1, expected)) * elapsed;
                }
                bool unmet = measured.Fulfillment < 1 && oldPhase.Goals.Count > 0;
                stalls += unmet && measured.Resources == 0 && measured.QueuedCopies > 0 ? elapsed : 0;
                // Preserve money for the largest next prerequisite and a minute of requested spending.
                long protectedCash = EconomyHeadlessObjective.ProtectedCash(oldPhase, definitions);
                idleCash += unmet && measured.Resources > protectedCash ? elapsed : 0;
                sampledTick = match.CurrentTick;
                sampledIncome = player.EarnedResources;
                measured = Measure();
                if (captureTimeline)
                {
                    timeline.Add(measured);
                }
            }
        }
        var result = match.CreateResult();
        if (result.AiFailures.Count > 0)
        {
            throw new InvalidOperationException($"Headless AI failed: {result.AiFailures[0].Message}");
        }
        double fulfillment = measured.Fulfillment;
        double mean = integral / episode.MaximumTicks;
        double incomeUtility = incomeIntegral / episode.MaximumTicks;
        double deadlineSatisfaction = deadlines == 0 ? mean : deadlineTotal / deadlines;
        double stallFraction = stalls / episode.MaximumTicks;
        double idleCashFraction = idleCash / episode.MaximumTicks;
        double rejected = (double)bot.Rejections / Math.Max(1, bot.Actions + bot.Rejections);
        var evaluation = new EconomyPolicyEvaluation(episode.Name, EconomyHeadlessObjective.Score(fulfillment, mean,
            incomeUtility, deadlineSatisfaction, stallFraction, idleCashFraction, rejected),
            fulfillment, mean, player.EarnedResources, player.Resources, bot.Actions, bot.Rejections);
        var buildings = match.State.Map.Entities.OfType<Building>().Where(building => building.OwnerId == 1 && !building.IsDestroyed).ToArray();
        int extractors = buildings.Count(building => definitions.Products.TryGetValue(building.DefinitionId, out var definition) && definition.IsExtractor);
        int tankers = match.State.Map.Entities.OfType<Vehicle>().Count(unit => unit.OwnerId == 1 && !unit.IsDestroyed && unit.IsTanker);
        return new(evaluation, match.CurrentTick, timer.Elapsed.TotalSeconds, result.StateHash, result.Metadata.MapHash,
            result.AiFailures.Count, extractors, tankers, buildings.Length, buildings.Length == 0 ? 0 : buildings.Max(building => building.UpgradeLevel))
        {
            IncomeUtility = incomeUtility, DeadlineSatisfaction = deadlineSatisfaction,
            ResourceStallFraction = stallFraction, IdleCashFraction = idleCashFraction,
            FirstIncomeTick = firstIncome, LossesApplied = lossesApplied, Timeline = timeline.AsReadOnly(),
            LossResults = recovery.LossResults(match, episode, definitions), Depletion = recovery.DepletionResult(player.EarnedResources),
            ExecutionIssues = issues.AsReadOnly(),
            FinalGoalProgress = new System.Collections.ObjectModel.ReadOnlyDictionary<string, double>(
                episode.PhaseAt(match.CurrentTick).Goals.ToDictionary(goal => $"{goal.Kind}:{goal.Role}", Progress)),
        };

        /// <summary>Measures completed living assets; queues and submitted commands earn no completion credit.</summary>
        double Progress(EconomyHeadlessGoal goal)
        {
            if (goal.Target == 0)
            {
                return 1;
            }
            var product = definitions.Resolve(goal.Role)!;
            var own = match.State.Map.Entities.OfType<DamageableEntity>().Where(entity =>
                entity.OwnerId == 1 && !entity.IsDestroyed && Matches(entity, product));
            double current = goal.Kind == EconomyHeadlessGoalKind.Upgrade
                ? own.OfType<Building>().Where(building => building.State == GameCoreLib.Enums.StructureState.Operational)
                    .Select(building => building.UpgradeLevel).DefaultIfEmpty(0).Max()
                : own.Count(entity => entity is not Building building || building.State == GameCoreLib.Enums.StructureState.Operational);
            return Math.Min(1, current / goal.Target);
        }

        /// <summary>Captures the current strategy and actual simulation outcome for interval integration.</summary>
        EconomyHeadlessTimelineSample Measure()
        {
            var phase = episode.PhaseAt(match.CurrentTick);
            double weight = 0, sum = 0;
            var progress = new Dictionary<string, double>();
            foreach (var goal in phase.Goals)
            {
                double importance = goal.Priority == EconomyGoalPriority.Urgent ? 2 : 1;
                importance *= goal.Kind == EconomyHeadlessGoalKind.Buildings ? 0.25 : goal.Kind == EconomyHeadlessGoalKind.Upgrade ? 0.5 : 1;
                weight += importance;
                double completed = Progress(goal);
                sum += importance * completed;
                if (captureTimeline)
                {
                    progress.Add($"{goal.Kind}:{goal.Role}", completed);
                }
            }
            var ownBuildings = match.State.Map.Entities.OfType<Building>().Where(building => building.OwnerId == 1 && !building.IsDestroyed).ToArray();
            return new(match.CurrentTick, weight == 0 ? 1 : sum / weight, player.Resources, player.EarnedResources,
                ownBuildings.Count(building => definitions.Products.TryGetValue(building.DefinitionId, out var product) && product.IsExtractor),
                match.State.Map.Entities.OfType<Vehicle>().Count(unit => unit.OwnerId == 1 && !unit.IsDestroyed && unit.IsTanker),
                ownBuildings.Length, bot.LastContext?.Observation.Orders.Sum(order => order.RemainingCount) ?? 0, phase.Tick)
            {
                GoalProgress = new System.Collections.ObjectModel.ReadOnlyDictionary<string, double>(progress),
            };
        }
    }

    /// <summary>Matches normal products and saved prototype designs without rewarding other owners or product variants.</summary>
    private static bool Matches(DamageableEntity entity, EconomyProduct product) => entity switch
    {
        Building building => product.IsBuilding && building.DefinitionId == (product.GameDefinitionId == 0 ? product.Id : product.GameDefinitionId),
        MobileEntity unit => !product.IsBuilding && unit.DefinitionId == (product.GameDefinitionId == 0 ? product.Id : product.GameDefinitionId) &&
            (unit is not Vehicle vehicle || vehicle.PrototypeConfigurationWord == product.DesignWord),
        _ => false,
    };
}
