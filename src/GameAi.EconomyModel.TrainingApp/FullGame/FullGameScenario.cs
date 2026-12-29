using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotArgon;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Models;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.Exploration;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameRecordingLib;

namespace GameAi.EconomyModel.TrainingApp.FullGame;

/// <summary>Runs normal-cost, automatic-demand Neon against real opponents; interventions remain outside actor inputs.</summary>
internal sealed class FullGameScenario : IPlayerAiFactory
{
    private NeonModelBundle _bundle = null!;
    private bool _useDefaultFactory;
    private FixedVector2 _raidDestination;
    private int _raidTick;
    public string Id { get; } = "neon-full-game-" + Guid.NewGuid().ToString("N");
    public string DisplayName => "Neon full-game training";

    /// <summary>Registers isolated factories without replacing another host's frozen opponent selection.</summary>
    internal FullGameScenario() => PlayerAiCatalog.Register(this);

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => configurationId switch
    {
        "raid" => new ScriptedRaidPlayer(setup, _raidDestination, _raidTick),
        "argon" => new ArgonPlayerAiFactory().Create(setup, "balanced"),
        _ => new NeonPlayerAiFactory(_useDefaultFactory ? null : _bundle).Create(setup, configurationId),
    };

    /// <summary>Runs a full external objective and records decisions, effects, failures and exact model identity.</summary>
    internal FullGameResult Run(FullGameEpisode episode, FullGameConfiguration config, NeonModelBundle bundle,
        CancellationToken token, string? recording = null, IMatchObserver? observer = null, bool captureDecisions = true, bool useDefaultFactory = false,
        IEconomyDecisionPolicy? economyTeacher = null)
    {
        if (episode.Opponent == "recovery") return Recovery(episode, config, bundle, token);
        _bundle = bundle;
        _useDefaultFactory = useDefaultFactory;
        int size = 112 + episode.MapFamily * 8, far = size - 24;
        int home = episode.Swapped ? far : 24;
        _raidDestination = FixedVector2.FromPixels(home * 32, home * 32);
        _raidTick = config.RaidTick;
        var level = new GameLevel(new GameMap(size, size));
        foreach (int start in new[] { 24, far })
        {
            level.AddStartPosition(new StartPosition { PosX = start * 32, PosY = start * 32 });
            int direction = start == 24 ? 1 : -1;
            foreach (int offset in new[] { 8, 14 })
                level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((start + direction * offset) * 32,
                    (start + direction * (4 + episode.MapFamily)) * 32), 0, 16,
                    new Guid(episode.Seed, (short)start, (short)offset, new byte[8])));
        }
        using var recorder = recording is null ? null : new MatchRecorder(new MatchRecorderOptions
        { OutputDirectory = recording, SampleIntervalTicks = 200, Revision = RecordingRevision.TryDetect() });
        PlayerAiSelection? opponent = episode.Opponent switch
        {
            "argon" => new(Id, "argon"), "raid" => new(Id, "raid"), "passive" => null,
            _ => throw new ArgumentException("Unknown opponent."),
        };
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, episode.Faction, 1, aiSelection: new(Id)),
             new HeadlessPlayerSetup(2, episode.Faction, 2, aiSelection: opponent)])
        {
            Resources = config.InitialResources, RandomSeed = episode.Seed, StartingForce = HeadlessStartingForce.Standard,
            FogOfWarMode = episode.Fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = episode.Swapped ? 1 : 0, [2] = episode.Swapped ? 0 : 1 },
        }, observer ?? recorder);
        var neon = (NeonPlayerAi)match.ComputerPlayers.Single(player => player.PlayerId == 1);
        neon.SetOnlineLearning(config.OnlineLearning);
        if (neon.ModelBundleId != bundle.Id) throw new InvalidOperationException("Factory did not load the registered model bundle.");
        var opening = neon.Commander.Managers.OfType<OpeningManager>().Single();
        var economy = neon.Commander.Managers.OfType<EconomyManager>().Single();
        economy.TrainingPolicy = economyTeacher;
        var combat = neon.Commander.Managers.OfType<CombatManager>().Single();
        var exploration = neon.Commander.Managers.OfType<ExplorationManager>().Single();
        var strategy = neon.Commander.Managers.OfType<StrategyManager>().Single();
        foreach (var account in match.State.Production.Players.Values)
            if (account.ProductionCostPercent != 100 || account.ProductionTimePercent != 100)
                throw new InvalidOperationException("NN7 requires equal normal production factors.");

        var definitions = GameEconomyDefinitions.Capture(episode.Faction);
        int[] supported = [definitions.Roles[BuildOrderRoles.InfantryType1], .. definitions.Products.Values
            .Where(product => product.Id != definitions.Roles[BuildOrderRoles.InfantryType1] && AiBotNeon.Composition.ArmyCapabilities.IsCombatUnit(product.Id))
            .Select(product => product.Id)];
        var initialUnits = match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1).Select(unit => unit.Id).ToHashSet();
        var produced = new HashSet<Guid>();
        var progress = new List<FullGameProgress>();
        var failures = new List<FullGameRejection>();
        var enemyHealth = match.State.Map.Entities.OfType<DamageableEntity>().Where(entity => entity.OwnerId == 2)
            .ToDictionary(entity => entity.Id, entity => (Maximum: entity.HitPoints, Minimum: entity.HitPoints));
        var actions = new Dictionary<string, int>();
        using var decisions = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int responses = 0, raidUnits = 0;
        bool threatened = false, conflict = false;
        int? openingTick = null, incomeTick = null, threatTick = null, responseTick = null;
        var account1 = match.State.Production.Players[1];
        combat.DecisionObserver = (choices, selected) =>
        {
            string action = choices[selected].Action.ToString();
            actions[action] = actions.GetValueOrDefault(action) + 1;
            if (threatened && choices[selected].Action is CombatAction.Defend or CombatAction.AttackUnit or CombatAction.Retreat)
            {
                responses++;
                responseTick ??= match.CurrentTick;
            }
            Hash("combat", new { choices, selected, combat.LastScores });
        };
        exploration.DecisionObserver = (choices, selected) => Hash("exploration", new { choices, selected, exploration.LastScores });
        opening.Placement!.DecisionObserver = (choices, selected) => Hash("placement", new { choices, selected });
        strategy.Composition!.DecisionObserver = (_, choices, selected) => Hash("composition", new { choices, selected });
        economy.DecisionObserver = (context, candidates, decision) =>
        {
            foreach (var feedback in context.Feedback.Where(feedback => feedback.Status == EconomyActionStatus.Rejected))
                failures.Add(new(context.Observation.Tick, feedback.IntentId, feedback.Reason));
            // Intent GUIDs identify retries inside one match; they are not choices or deterministic command inputs.
            Hash("economy", new { context.Observation.Tick, candidates,
                Actions = decision.Actions.Select(intent => new { intent.Action, intent.GoalId }) });
        };
        int strategyTick = -1;
        int limit = episode.Opponent == "passive" ? config.MaximumTicks : config.ContestTicks;
        while (!match.IsComplete && match.CurrentTick < limit)
        {
            token.ThrowIfCancellationRequested();
            if (episode.Opponent == "raid" && match.CurrentTick == config.RaidTick)
            {
                int direction = home == 24 ? 1 : -1;
                for (int index = 0; index < 6; index++)
                {
                    var unit = CombatScenarioUnits.Create(supported[0], 2,
                        FixedVector2.FromPixels((home + direction * (18 + index % 3)) * 32, (home + direction * (3 + index / 3)) * 32),
                        new Guid(0x70000000 + index, (short)episode.MapFamily, 7, new byte[8]));
                    match.State.Map.AddEntity(unit);
                    enemyHealth.Add(unit.Id, (unit.HitPoints, unit.HitPoints));
                    raidUnits++;
                }
            }
            match.AdvanceTick();
            if (account1.EarnedResources > 0) incomeTick ??= match.CurrentTick;
            if (opening.IsCompleted) openingTick ??= match.CurrentTick;
            conflict |= combat.ClaimedUnits.Overlaps(exploration.ClaimedUnits) ||
                economy.Placement.ClearingUnitIds.Overlaps(exploration.ClaimedUnits) ||
                economy.Placement.ClearingUnitIds.Overlaps(combat.ClaimedUnits);
            threatened = strategy.LastObservation?.NearbyThreatStrength > 0;
            if (threatened) threatTick ??= match.CurrentTick;
            if (strategy.Controller.LastEvaluationTick != strategyTick)
            {
                strategyTick = strategy.Controller.LastEvaluationTick;
                Hash("strategy", new { strategy.LastFeatures, strategy.Controller.Candidates, strategy.Controller.LastScores, strategy.Controller.Current });
            }
            foreach (var unit in match.State.Map.Entities.OfType<MobileEntity>())
                if (unit.OwnerId == 1 && !unit.IsDestroyed && !unit.IsLeavingProducer && !initialUnits.Contains(unit.Id) && supported.Contains(unit.DefinitionId))
                    produced.Add(unit.Id);
            if (match.CurrentTick % 2000 == 0)
                progress.Add(new(match.CurrentTick, account1.EarnedResources, produced.Count, account1.Kills, account1.Losses, combat.AcceptedCommands));
            // Only initial targets and registered raiders contribute progress: repeated enemy rebuilding cannot farm reward.
            var live = match.State.Map.Entities.OfType<DamageableEntity>().Where(entity => entity.OwnerId == 2).ToDictionary(entity => entity.Id);
            foreach (var id in enemyHealth.Keys.ToArray())
            {
                var health = enemyHealth[id];
                // Deployment also removes mobile entities; disappearance alone is not combat damage.
                enemyHealth[id] = (health.Maximum, Math.Min(health.Minimum, live.GetValueOrDefault(id)?.HitPoints ?? health.Minimum));
            }
        }
        recorder?.Complete(match);
        var result = match.CreateResult();
        var own = result.Players.Single(player => player.PlayerId == 1);
        bool failed = result.AiFailures.Count != 0 || conflict;
        var outcome = Classify(result, episode.Opponent == "raid", failed);
        int rejections = economy.RejectedActions + combat.RejectedCommands + exploration.RejectedCommands;
        bool meaningful = economy.AcceptedActions > 0 && combat.AcceptedCommands > 0;
        bool functional = !failed && meaningful && (episode.Opponent == "argon" ||
            openingTick is not null && incomeTick is not null && produced.Count > 0 && rejections == 0 &&
            (episode.Opponent == "passive" ? outcome == FullGameOutcome.Victory :
                raidUnits == 6 && responses > 0 && own.Kills > 0 && outcome is FullGameOutcome.Survived or FullGameOutcome.Victory));
        int survivors = match.State.Map.Entities.OfType<MobileEntity>().Count(unit => unit.OwnerId == 1 && !unit.IsDestroyed && supported.Contains(unit.DefinitionId));
        double damage = 1 - enemyHealth.Values.Sum(health => (double)health.Minimum) / Math.Max(1, enemyHealth.Values.Sum(health => (double)health.Maximum));
        return new(episode, bundle.Id, result, outcome, functional, openingTick, incomeTick, account1.EarnedResources,
            produced.Count, economy.AcceptedActions, combat.AcceptedCommands, rejections, conflict, raidUnits, responses,
            damage, survivors, actions, Convert.ToHexString(decisions.GetHashAndReset()),
            functional ? null : JsonSerializer.Serialize(neon.DescribeState()))
            { Progress = progress, EconomicFailures = failures, FundedIdleDecisions = economy.FundedIdleDecisions,
                ProductionDecisions = economy.ProductionDecisions, OnlineLearning = config.OnlineLearning,
                FirstResponseTicks = responseTick - threatTick, UrgentEvaluations = combat.UrgentEvaluations,
                RallyOutcomes = opening.Placement.Learning.Outcomes, CombatOutcomes = combat.Learning.Experience.Outcomes,
                EconomicOutcomes = economy.Learning.Experience.Outcomes, CancelledEconomicTrials = economy.Learning.CancelledTrials };

        /// <summary>Hashes detached decisions without exposing privileged evaluator information to a policy.</summary>
        void Hash(string policy, object data)
        {
            if (captureDecisions) decisions.AppendData(JsonSerializer.SerializeToUtf8Bytes(
                new { Tick = match.CurrentTick, Policy = policy, Data = data }, new JsonSerializerOptions { IncludeFields = true }));
        }
    }

    /// <summary>Preserves distinct defeat, draw and timeout reporting; survival is an explicit external objective.</summary>
    internal static FullGameOutcome Classify(HeadlessMatchResult match, bool survival, bool failed)
    {
        if (failed) return FullGameOutcome.Failure;
        if (match.WinningPlayerIds.Contains(1)) return FullGameOutcome.Victory;
        if (match.Players.Single(player => player.PlayerId == 1).IsEliminated || match.WinningPlayerIds.Count > 0) return FullGameOutcome.Defeat;
        if (match.Outcome == HeadlessMatchOutcome.Decided) return FullGameOutcome.Draw;
        return survival ? FullGameOutcome.Survived : FullGameOutcome.Timeout;
    }

    /// <summary>Retains the real distant-source depletion/endgame regression as a validation veto.</summary>
    private static FullGameResult Recovery(FullGameEpisode episode, FullGameConfiguration config, NeonModelBundle bundle, CancellationToken token)
    {
        var result = new ExplorationScenario().Run(new("depletion", episode.Faction, episode.Seed, episode.MapFamily),
            new ExplorationConfiguration { MaximumTicks = config.MaximumTicks }, bundle, false, null, token,
            observeDistantSource: true, onlineLearning: config.OnlineLearning);
        var outcome = Classify(result.Match, false, result.Match.AiFailures.Count != 0 || result.OwnershipConflict);
        return new(episode, bundle.Id, result.Match, outcome, result.Passed, null, null, null,
            null, null, null, result.Rejections + result.EconomyRejections + result.CombatRejections, result.OwnershipConflict,
            0, 0, result.Eliminated ? 1 : 0, null, result.Actions, result.Decisions, result.Diagnostic)
        { RestoredIncomeTick = result.RestoredIncomeTick, DeliveredRecoveryOil = result.DeliveredOil, OnlineLearning = config.OnlineLearning,
            RallyOutcomes = result.RallyOutcomes, CombatOutcomes = result.CombatOutcomes, EconomicOutcomes = result.EconomicOutcomes,
            CancelledEconomicTrials = result.CancelledEconomicTrials, UrgentEvaluations = result.UrgentEvaluations };
    }
}
