using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Runs Neon's actual managers with learned or reference strategy and a fixed economic model.</summary>
/// <remarks>The bot receives no external objectives, episode horizon, future losses or scripted phases.</remarks>
internal sealed class StrategyHeadlessPlayerAi : IEconomyHeadlessPlayerAi, IAiStateSource
{
    private readonly EconomyDefinitions _definitions;
    private readonly List<RankingImitationSample>? _samples;
    private readonly List<StrategyDecisionSample>? _decisions;
    private readonly List<StrategyExecutionIssue>? _executionIssues;
    private readonly StrategyManager _strategy;
    private readonly EconomyManager _economy;
    private int _sampledEvaluation;

    /// <summary>Gets this player's independent live manager integration.</summary>
    internal NeonCommander Commander { get; }

    /// <summary>Gets optional matched-observation teacher labels on neural training trajectories; labels issue no commands.</summary>
    internal List<RankingImitationSample>? Corrections { get; init; }
    /// <inheritdoc/>
    public int PlayerId { get; }
    /// <inheritdoc/>
    public AiSkillProfile Profile { get; }
    /// <inheritdoc/>
    public int Actions => _economy.AcceptedActions;
    /// <inheritdoc/>
    public int Rejections => _economy.RejectedActions;
    /// <inheritdoc/>
    public EconomyDecisionContext? LastContext => _economy.LastContext;

    /// <inheritdoc/>
    public IReadOnlyList<AiStateEntry> DescribeState() => Commander.DescribeState();

    /// <summary>Creates isolated managers without passing any scenario schedule to the strategy.</summary>
    internal StrategyHeadlessPlayerAi(AiPlayerSetup setup, EconomyDefinitions definitions, int decisionIntervalTicks,
        NeuralEconomyModel economyModel, NeuralStrategyModel? strategyModel, List<RankingImitationSample>? samples,
        List<StrategyDecisionSample>? decisions = null, List<StrategyExecutionIssue>? executionIssues = null)
    {
        _definitions = definitions;
        _samples = samples;
        _decisions = decisions;
        _executionIssues = executionIssues;
        PlayerId = setup.PlayerId;
        Profile = new(MultiplayerAiSkill.Normal, decisionIntervalTicks, 8);
        IStrategyPolicy policy = strategyModel is null ? new ReferenceStrategyPolicy() : new NeuralStrategyPolicy(strategyModel);
        Commander = new(setup.RandomSeed, decisionIntervalTicks, economyModel, policy);
        _strategy = Commander.Managers.OfType<StrategyManager>().Single();
        _economy = Commander.Managers.OfType<EconomyManager>().Single();
    }

    /// <inheritdoc/>
    public void Prepare(AiWorldView world)
    {
        Commander.Prepare(world);
        CaptureDemonstration();
    }

    /// <inheritdoc/>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        Commander.Think(world, commands);
        CaptureFeedback(world.CurrentTick);
        CaptureDemonstration();
    }

    /// <summary>Records actual rejected feedback from this decision without changing accounting or classification.</summary>
    private void CaptureFeedback(int tick)
    {
        if (_executionIssues is null || _economy.LastContext is not { } context || context.Observation.Tick != tick)
        {
            return;
        }
        foreach (var feedback in context.Feedback.Where(feedback => feedback.Status == EconomyActionStatus.Rejected))
        {
            _executionIssues.Add(new(tick, feedback.Reason ?? "Unspecified execution failure."));
        }
    }

    /// <summary>Records actual teacher choices only when rankings were evaluated, including hold behavior.</summary>
    private void CaptureDemonstration()
    {
        if (_sampledEvaluation == _strategy.Controller.EvaluationCount)
        {
            return;
        }
        _sampledEvaluation = _strategy.Controller.EvaluationCount;
        var candidates = _strategy.Controller.Candidates;
        if (_strategy.LastObservation is not { } observation || _strategy.Controller.Current is not { } plan)
        {
            return;
        }
        _decisions?.Add(new(observation.Economy.Tick, plan.Kind, plan.IsEmergency, _strategy.Controller.SwitchCount,
            observation.ArmyCount(_definitions), observation.HasIncomeChain(_definitions), observation.MissingEstablishedBuildings.Count,
            observation.RecentUnitLosses, plan.Demand.Goals.Count, plan.AllowedExpansionSourceIds.Count)
        {
            Policy = _strategy.Controller.PolicyName, Scores = _strategy.Controller.LastScores,
        });
        if (Corrections is not null && candidates.Count > 1)
        {
            var teacher = new ReferenceStrategyPolicy();
            int preferred = Enumerable.Range(0, candidates.Count)
                .OrderByDescending(index => teacher.Score(observation, _definitions, candidates[index]))
                .ThenBy(index => candidates[index].Kind).First();
            Corrections.Add(new(candidates.Select(candidate => StrategyCandidateEncoder.Encode(observation, _definitions, candidate)), preferred));
        }
        if (_samples is null || candidates.Count < 2)
        {
            return;
        }
        int selected = Enumerable.Range(0, candidates.Count).Single(index => candidates[index].Kind == _strategy.Controller.Current!.Kind);
        _samples.Add(new(candidates.Select(candidate => StrategyCandidateEncoder.Encode(observation, _definitions, candidate)), selected));
    }
}
