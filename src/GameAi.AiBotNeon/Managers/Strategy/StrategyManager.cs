using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Managers.Demand;
using GameAi.AiBotNeon.Strategy;
using GameAi.AiBotNeon.Composition;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.AiBotNeon.Managers.Strategy;

/// <summary>Publishes dynamic strategic targets before the economy runs; this manager never submits gameplay commands.</summary>
public sealed partial class StrategyManager(DemandManager demand, IStrategyPolicy? policy = null, NeuralCompositionModel? compositionModel = null, ExplorationManager? exploration = null,
    Air.AirMissionManager? air = null, BunkerManager? bunker = null) : GameManager
{
    /// <summary>Gets the optional NN4 army composition controller.</summary>
    public CompositionController? Composition { get; } = compositionModel is null ? null : new(compositionModel);

    private readonly GameStrategyObservation _observations = new(exploration?.Knowledge);
    private EconomyDefinitions? _definitions;

    /// <summary>Gets this player's independent strategy selection and hold state.</summary>
    public StrategyController Controller { get; } = new(policy);

    /// <summary>Gets the latest detached strategy input.</summary>
    public StrategyObservation? LastObservation { get; private set; }

    /// <summary>Gets the encoded input corresponding to the last strategy decision.</summary>
    public IReadOnlyList<float> LastFeatures { get; private set; } = [];

    /// <inheritdoc/>
    protected override void OnPrepare(AiWorldView world)
    {
        _definitions = GameEconomyDefinitions.Capture(world);
        if (!_restored) Publish(world);
    }

    /// <inheritdoc/>
    protected override void OnDecide(AiWorldView world, AiCommandIssuer commands) => Publish(world);

    /// <summary>Captures permitted inputs, selects a package and publishes a complete demand snapshot.</summary>
    private void Publish(AiWorldView world)
    {
        if (_definitions is null || demand.HasExternalDemand)
        {
            return;
        }
        var observation = _observations.Capture(world, _definitions, Controller.Current?.Kind,
            Controller.StrategySinceTick, demand.ResourceReserve);
        LastObservation = observation;
        LastFeatures = Array.AsReadOnly(StrategyFeatureEncoder.Encode(observation, _definitions));
        StrategyPlan plan = Controller.Decide(observation, _definitions);
        if (Composition is not null)
        {
            int evaluations = Composition.EvaluationCount;
            plan = Composition.Decide(observation, _definitions, plan);
            if (Composition.EvaluationCount != evaluations)
            {
                world.Decisions.Record(Name, "Composition", plan.Reason, values: new Dictionary<string, object?>
                {
                    ["policy"] = Composition.TrainingPolicy is null ? nameof(NeuralCompositionModel) : "OfflineCompositionTeacher",
                    ["action"] = Composition.Current?.Action.ToString(), ["basic"] = Composition.Current?.Basic,
                    ["secondary"] = Composition.Current?.Secondary, ["vehicles"] = Composition.Current?.Vehicles,
                    ["aircraft"] = Composition.Current?.Aircraft, ["antiAir"] = Composition.Current?.AntiAir,
                    ["repairBay"] = Composition.Current?.RepairBay,
                    ["scores"] = Composition.Scores, ["alternatives"] = Composition.Candidates.Select(choice => choice.Action.ToString()).ToArray(),
                });
            }
        }
        if (exploration is not null) plan = exploration.Apply(world, plan);
        if (air is not null) plan = air.Apply(world, observation, plan);
        if (bunker is not null) plan = bunker.Apply(world, observation, plan);
        demand.PublishStrategy(plan);
        world.Decisions.Record(Name, plan.Kind.ToString(), plan.Reason, values: new Dictionary<string, object?>
        {
            ["goals"] = plan.Demand.Goals.Count,
            ["desiredIncome"] = plan.Demand.Capacity.DesiredIncomePerSecond,
            ["maximumSources"] = plan.Demand.Capacity.MaximumActiveSources,
            ["reserve"] = plan.ResourceReserve,
            ["nearbyThreats"] = observation.NearbyThreatStrength,
            ["recentUnitLosses"] = observation.RecentUnitLosses,
            ["strategySinceTick"] = Controller.StrategySinceTick,
            ["policy"] = Controller.PolicyName,
            ["rankingTick"] = Controller.LastEvaluationTick,
            ["scores"] = Controller.LastScores.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value),
        });
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries) => entries.Add(new(Name, "Strategy",
        new Dictionary<string, object?>
        {
            ["strategy"] = Controller.Current?.Kind.ToString(),
            ["policy"] = Controller.PolicyName,
            ["evaluations"] = Controller.EvaluationCount,
            ["externalDemand"] = demand.HasExternalDemand,
            ["switches"] = Controller.SwitchCount,
            ["candidates"] = Controller.Candidates.Count,
            ["featureSchema"] = StrategyFeatureEncoder.Schema,
            ["packageSchema"] = StrategyCandidates.Schema,
            ["goals"] = demand.Demand.Goals.Count,
            ["desiredIncome"] = demand.Demand.Capacity.DesiredIncomePerSecond,
        }));
}
