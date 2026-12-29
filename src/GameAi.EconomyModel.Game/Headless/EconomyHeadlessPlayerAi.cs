using GameAi.BuildOrder;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.Game;

/// <summary>A small economic exercise bot; all spending uses the shared adapter and military units stay near home.</summary>
/// <remarks>This bot supplies training demand, bootstrap deployment and gathering orders; it has no military strategy.</remarks>
public sealed class EconomyHeadlessPlayerAi : IEconomyHeadlessPlayerAi
{
    private readonly AiPlayerSetup _setup;
    private readonly EconomyDefinitions _definitions;
    private readonly EconomyHeadlessEpisode _episode;
    private readonly GameEconomyAdapter _adapter;
    private readonly IGameEconomyTrainingController? _controller;
    private readonly bool _legacy;
    private readonly ReferenceEconomyPolicy _reference = new();
    private readonly NeuralEconomyPolicy? _neural;
    private readonly List<EconomyImitationSample>? _samples;
    private readonly List<EconomyImitationSample>? _corrections;
    private readonly Action<EconomyDecisionContext, IReadOnlyList<EconomyActionCandidate>, EconomyDecision>? _decisionObserver;
    /// <summary>Optional offline intervention; ordinary matches never supply this diagnostic hook.</summary>
    private readonly Func<EconomyDecisionContext, IReadOnlyList<EconomyActionCandidate>, EconomyDecision, int?>? _intervention;
    private readonly HashSet<Guid> _gathered = [];
    private readonly HashSet<Guid> _rallied = [];
    private readonly HashSet<Guid> _rejected = [];

    /// <inheritdoc/>
    public int PlayerId => _setup.PlayerId;

    /// <inheritdoc/>
    public AiSkillProfile Profile { get; }

    /// <summary>Gets submitted economic action count, excluding bootstrap and gathering commands.</summary>
    public int Actions { get; private set; }

    /// <summary>Gets immediate execution failures and later unobserved/failed command effects.</summary>
    public int Rejections => _rejected.Count;

    /// <summary>Gets the most recent detached context for episode diagnostics.</summary>
    public EconomyDecisionContext? LastContext { get; private set; }

    /// <summary>Creates independent policy and execution state; immutable definitions and weights may be shared.</summary>
    public EconomyHeadlessPlayerAi(AiPlayerSetup setup, EconomyDefinitions definitions, EconomyHeadlessEpisode episode,
        NeuralEconomyModel? model = null, List<EconomyImitationSample>? demonstrations = null, IGameEconomyTrainingController? controller = null,
        List<EconomyImitationSample>? corrections = null,
        Action<EconomyDecisionContext, IReadOnlyList<EconomyActionCandidate>, EconomyDecision>? decisionObserver = null,
        Func<EconomyDecisionContext, IReadOnlyList<EconomyActionCandidate>, EconomyDecision, int?>? intervention = null)
    {
        if (corrections is not null && (model is null || model.FeatureCount != EconomyFeatureEncoder.Count))
        {
            throw new ArgumentException("Corrections require a current-schema neural actor.", nameof(corrections));
        }
        _setup = setup;
        _definitions = definitions;
        _episode = episode;
        _controller = controller;
        _legacy = model?.IsLegacy == true;
        _adapter = new(setup.PlayerId, definitions, controller?.Placement);
        _neural = model is null ? null : new(model);
        _samples = demonstrations;
        _corrections = corrections;
        _decisionObserver = decisionObserver;
        _intervention = intervention;
        Profile = new(MultiplayerAiSkill.Normal, episode.DecisionIntervalTicks, 8);
    }

    /// <inheritdoc/>
    public void Prepare(AiWorldView world) => _controller?.Prepare(world);

    /// <inheritdoc/>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        // Initial headquarters deployment is bootstrap, shared by reference and learned runs.
        if (_controller is not null && !_controller.BeginDecision(world, commands))
        {
            return;
        }
        if (_controller is null && !world.OwnStructureObservations.Any(building => building.State == StructureState.Operational))
        {
            var headquarters = world.OwnUnitObservations.FirstOrDefault(unit => AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId));
            if (headquarters is not null && world.Spatial.EvaluateDeploymentSite(headquarters.Id, headquarters.Position) == AiBuildingPlacementStatus.CanPlace)
            {
                commands.DeployHeadquarters(headquarters.Id);
            }
            return;
        }

        if (_controller is null)
        {
            Gather(world, commands);
        }
        var phase = _episode.PhaseAt(world.CurrentTick);
        var observation = _adapter.Observations.Capture(world, _definitions);
        var demand = phase.CreateDemand(_definitions, observation);
        var campHeadquarters = world.OwnStructureObservations.FirstOrDefault(building =>
            building.DefinitionId == _definitions.Roles[BuildOrderRoles.Headquarters] && building.State == StructureState.Operational);
        var home = campHeadquarters?.Position ?? FixedVector2.FromPixels(_setup.StartPosition.PosX, _setup.StartPosition.PosY);
        var allowed = world.VisibleOilPatchObservations.Where(source => !source.IsBurning && source.OilContent > 0 &&
            GameEconomyGeometry.DistanceInTiles(home, source.Position) <= 24 &&
            (!source.IsOccupied || world.OwnStructureObservations.Any(building =>
                building.DefinitionId == _definitions.Roles[BuildOrderRoles.OilExtractor] && GameEconomyGeometry.SameTile(building.Position, source.Position))))
            .Select(source => _adapter.Observations.Identify(source.Id));
        var context = _adapter.Capture(world, demand, new(phase.ResourceReserve, allowed), Profile.ThinkIntervalTicks);
        LastContext = context;
        foreach (var feedback in context.Feedback.Where(feedback => feedback.Status == EconomyActionStatus.Rejected))
        {
            _rejected.Add(feedback.IntentId);
            world.Decisions.Record(nameof(EconomyHeadlessPlayerAi), "ExecutionFeedback", feedback.Reason ?? "Unspecified execution failure.",
                values: new Dictionary<string, object?> { ["intentId"] = feedback.IntentId });
        }
        var candidates = _adapter.Candidates(world, context, _legacy);
        EconomyDecision decision;
        if (_neural is not null)
        {
            decision = _neural.Decide(context, candidates);
        }
        else
        {
            var preferred = _reference.Decide(context);
            var action = preferred.Actions.FirstOrDefault()?.Action;
            decision = candidates.Any(candidate => candidate.Action == action) ? preferred : EconomyDecision.Wait;
        }

        if (_corrections is not null && candidates.Count > 1)
        {
            // The teacher labels the neural actor's current permitted state, but never issues commands.
            var preferred = _reference.Decide(context).Actions.FirstOrDefault()?.Action;
            int label = Enumerable.Range(0, candidates.Count).FirstOrDefault(index => candidates[index].Action == preferred);
            _corrections.Add(new(candidates.Select(candidate => EconomyFeatureEncoder.Encode(context, candidate)), label, candidates[label].Action != decision.Actions.FirstOrDefault()?.Action));
        }
        if (_intervention?.Invoke(context, candidates, decision) is int replacement)
        {
            if ((uint)replacement >= (uint)candidates.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(replacement), "An intervention must select an offered candidate.");
            }
            decision = candidates[replacement].Decide();
        }
        _decisionObserver?.Invoke(context, candidates, decision);
        var results = _adapter.Execute(world, commands, context, decision);
        Actions += results.Count(feedback => feedback.Status == EconomyActionStatus.Accepted);
        foreach (var feedback in results.Where(feedback => feedback.Status == EconomyActionStatus.Rejected))
        {
            _rejected.Add(feedback.IntentId);
            world.Decisions.Record(nameof(EconomyHeadlessPlayerAi), "SubmissionRejected", feedback.Reason ?? "Unspecified submission failure.",
                values: new Dictionary<string, object?> { ["intentId"] = feedback.IntentId });
        }
        if (_samples is not null && candidates.Count > 1 && results.All(feedback => feedback.Status == EconomyActionStatus.Accepted))
        {
            var action = decision.Actions.FirstOrDefault()?.Action;
            int selected = Enumerable.Range(0, candidates.Count).First(index => candidates[index].Action == action);
            _samples.Add(new(candidates.Select(candidate => EconomyFeatureEncoder.Encode(context, candidate)), selected));
        }
        _controller?.EndDecision(world, commands);
    }

    /// <summary>Gathers infantry away from construction and transport lanes without spending or commanding economy vehicles.</summary>
    private void Gather(AiWorldView world, AiCommandIssuer commands)
    {
        int infantryFactory = _definitions.Roles[BuildOrderRoles.InfantryFactory];
        var destination = FixedVector2.FromPixels(_setup.StartPosition.PosX, _setup.StartPosition.PosY + 24 * 32);
        foreach (var producer in world.OwnStructureObservations.Where(building => building.DefinitionId == infantryFactory &&
            building.State == StructureState.Operational && !_rallied.Contains(building.Id)))
        {
            if (commands.SetRallyPoint(producer.Id, destination).Accepted)
            {
                _rallied.Add(producer.Id);
            }
        }
        foreach (var unit in world.OwnUnitObservations.Where(unit => unit.Kind == GameCoreLib.Production.ProductionProductKind.Infantry &&
            !unit.IsLeavingProducer && !_gathered.Contains(unit.Id)).Take(2))
        {
            int slot = _gathered.Count;
            var parking = FixedVector2.FromPixels(_setup.StartPosition.PosX + (slot % 8 * 2 - 8) * 32,
                _setup.StartPosition.PosY + (22 + slot / 8 % 8 * 2) * 32);
            if (commands.Move(unit.Id, parking).Accepted)
            {
                _gathered.Add(unit.Id);
            }
        }
    }
}
