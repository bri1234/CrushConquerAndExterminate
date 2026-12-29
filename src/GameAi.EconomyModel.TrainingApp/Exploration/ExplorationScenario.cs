using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Models;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.TrainingApp.Exploration;

/// <summary>Exercises ordinary NN4-plus-spatial players under fog, with explicit external depletion/loss interventions.</summary>
internal sealed class ExplorationScenario : IPlayerAiFactory
{
    private NeonModelBundle _bundle = null!;
    private bool _teacher;
    public string Id { get; } = "neon-exploration-" + Guid.NewGuid().ToString("N");
    public string DisplayName => "Neon exploration training";
    /// <summary>Registers an isolated normal-cost factory without replacing the lobby bot.</summary>
    internal ExplorationScenario() => PlayerAiCatalog.Register(this);
    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        var player = (NeonPlayerAi)new NeonPlayerAiFactory(_bundle).Create(setup, configurationId);
        player.Commander.Managers.OfType<ExplorationManager>().Single().TrainingPolicy = _teacher ? ExplorationTeacher.Select : null;
        return player;
    }

    /// <summary>Collects actual discovery, elimination, delivered income and scout recovery with deterministic decision hashes.</summary>
    internal ExplorationResult Run(ExplorationEpisode episode, ExplorationConfiguration config, NeonModelBundle bundle,
        bool teacher, List<RankingImitationSample>? samples, CancellationToken token, bool observeDistantSource = false,
        IReadOnlyList<int>? resumeTicks = null, MultiplayerFogOfWarMode fog = MultiplayerFogOfWarMode.LineOfSight, bool onlineLearning = true)
    {
        _bundle = bundle;
        _teacher = teacher;
        int far = 74 + episode.MapFamily * 4;
        int size = 104 + episode.MapFamily * 8;
        bool swapped = episode.Kind == "swapped";
        int home = swapped ? far : 20, enemy = swapped ? 20 : far;
        var definitions = GameEconomyDefinitions.Capture(episode.Faction);
        var level = new GameLevel(new GameMap(size, size));
        foreach (int coordinate in new[] { 20, far })
            level.AddStartPosition(new StartPosition { PosX = coordinate * 32, PosY = coordinate * 32 });
        var primaryId = new Guid(episode.Seed, 1, 0, new byte[8]);
        var distantId = new Guid(episode.Seed, 2, 0, new byte[8]);
        level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((home + 10) * 32, (home + 6) * 32), 0, 16, primaryId));
        level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((home + (swapped ? -36 : 36)) * 32, (home + 8) * 32), 0, 16, distantId));
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [new HeadlessPlayerSetup(1, episode.Faction, 1, aiSelection: new(Id)), new HeadlessPlayerSetup(2, episode.Faction, 2)])
        {
            Resources = config.InitialResources, RandomSeed = episode.Seed, StartingForce = HeadlessStartingForce.DeployedBase,
            FogOfWarMode = fog, ResumeTicks = resumeTicks ?? [],
            StartPositionIndices = new Dictionary<int, int> { [1] = swapped ? 1 : 0, [2] = swapped ? 0 : 1 },
        });
        var remaining = CompositionScenarioSetup.Building(definitions.Resolve(BuildOrderRoles.PowerStation)!.Id,
            enemy, home + (swapped ? -36 : 36), 30001, 2);
        match.State.Map.AddEntity(remaining);
        if (episode.Kind == "depletion")
            match.State.Map.AddEntity(CompositionScenarioSetup.Building(definitions.Resolve(BuildOrderRoles.PowerStation)!.Id,
                12, size - 12, 30002, 2));
        var player = (NeonPlayerAi)match.ComputerPlayers.Single();
        player.SetOnlineLearning(onlineLearning);
        // A recovery-only objective may start one existing scout beside the replacement source.
        // Visibility still comes from a real own unit; no hidden source is inserted into actor memory.
        if (observeDistantSource)
        {
            var scout = match.State.Map.Entities.OfType<Infantry>().Where(unit => unit.OwnerId == 1).OrderBy(unit => unit.Id).First();
            scout.Position = FixedVector2.FromPixels((home + (swapped ? -32 : 32)) * 32, (home + 8) * 32);
        }
        var exploration = player.Commander.Managers.OfType<ExplorationManager>().Single();
        var combat = player.Commander.Managers.OfType<CombatManager>().Single();
        var economy = player.Commander.Managers.OfType<EconomyManager>().Single();
        var account = match.State.Production.Players[1];
        if (account.ProductionCostPercent != 100 || account.ProductionTimePercent != 100)
            throw new InvalidOperationException("NN5 requires normal production factors.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var actions = new Dictionary<string, int>();
        var sources = new HashSet<Guid>();
        int? discovered = null, restored = null;
        int appliedLosses = 0;
        bool depleted = false, hadIncome = false, overlap = false;
        long previousIncome = 0;
        int delivered = 0;
        var cargo = new Dictionary<Guid, int>();
        var loadedFromDistant = new HashSet<Guid>();
        Action<IReadOnlyList<ExplorationChoice>, int> observeChoices = (choices, selected) =>
        {
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { Tick = match.CurrentTick, selected,
                Choices = choices.Select(choice => new { choice.Action, choice.Unit, choice.Source, choice.Group,
                    X = choice.Destination.X.RawValue, Y = choice.Destination.Y.RawValue, choice.Features }), Scores = exploration.LastScores }));
            string action = (choices[0].Features[ExplorationFeatures.IsExpansion] == 1 ? "Expansion/" : "Scout/") + choices[selected].Action + (choices[selected].Group ? "Group" : "");
            actions[action] = actions.GetValueOrDefault(action) + 1;
            if (choices[selected].Source is { } source) sources.Add(source);
            if (samples is not null && choices.Count > 1)
                samples.Add(new(choices.Select(choice => choice.Features), ExplorationTeacher.Select(choices)));
        };
        exploration.DecisionObserver = observeChoices;
        while (!match.IsComplete && match.CurrentTick < config.MaximumTicks)
        {
            token.ThrowIfCancellationRequested();
            if (match.CurrentTick == config.ChangeTick)
            {
                if (episode.Kind == "depletion")
                {
                    hadIncome = account.EarnedResources > 0;
                    ExplorationScenarioSetup.Deplete(match, primaryId);
                    depleted = true;
                }
                if (episode.Kind == "scout-loss")
                    foreach (var unit in match.State.Map.Entities.OfType<MobileEntity>().Where(unit => exploration.ClaimedUnits.Contains(unit.Id)).OrderBy(unit => unit.Id).Take(1).ToArray())
                    {
                        new DamageResolver(match.State.Map, match.State.Production.Players, match.State.Match).Apply(unit, int.MaxValue);
                        appliedLosses++;
                    }
            }
            match.AdvanceTick();
            if (!ReferenceEquals(player, match.ComputerPlayers.Single()))
            {
                player = (NeonPlayerAi)match.ComputerPlayers.Single();
                exploration = player.Commander.Managers.OfType<ExplorationManager>().Single();
                combat = player.Commander.Managers.OfType<CombatManager>().Single();
                economy = player.Commander.Managers.OfType<EconomyManager>().Single();
                exploration.DecisionObserver = observeChoices;
                account = match.State.Production.Players[1];
            }
            if (exploration.Knowledge.Contacts.Any()) discovered ??= match.CurrentTick;
            overlap |= exploration.ClaimedUnits.Overlaps(combat.ClaimedUnits);
            if (depleted && restored is null)
            {
                var patch = match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.Id == distantId);
                var rig = match.State.Map.Entities.OfType<Building>().FirstOrDefault(building => building.Id == patch.OccupyingExtractorId);
                foreach (var tanker in match.State.Map.Entities.OfType<Vehicle>().Where(unit => unit.OwnerId == 1 && unit.IsTanker))
                {
                    int before = cargo.GetValueOrDefault(tanker.Id);
                    if (tanker.TankContent > before && tanker.AutomaticOilExtractorId == rig?.Id && rig is not null)
                        loadedFromDistant.Add(tanker.Id);
                    if (loadedFromDistant.Contains(tanker.Id) && tanker.TankContent < before && account.EarnedResources > previousIncome)
                    {
                        delivered += before - tanker.TankContent;
                        restored = match.CurrentTick;
                    }
                    cargo[tanker.Id] = tanker.TankContent;
                }
            }
            previousIncome = account.EarnedResources;
        }
        var result = match.CreateResult();
        bool eliminated = result.WinningPlayerIds.Contains(1) && !match.State.Map.Entities.OfType<Building>().Any(building => building.Id == remaining.Id && !building.IsDestroyed);
        bool passed = result.AiFailures.Count == 0 && exploration.RejectedCommands == 0 && economy.RejectedActions == 0 && combat.RejectedCommands == 0 && !overlap &&
            (episode.Kind == "depletion" ? depleted && hadIncome && restored is not null && sources.Contains(distantId) && eliminated
                : discovered > 1 && eliminated && (episode.Kind != "scout-loss" || appliedLosses == 1 && exploration.ScoutLosses >= 1 && exploration.LastRecoveryTicks is not null));
        return new(episode, result, discovered, eliminated, depleted, hadIncome, restored, appliedLosses,
            exploration.ScoutLosses, exploration.LastRecoveryTicks, exploration.RejectedCommands, economy.RejectedActions, combat.RejectedCommands,
            overlap, delivered, sources.Order().ToArray(), actions, Convert.ToHexString(hash.GetHashAndReset()), passed && eliminated ? null : JsonSerializer.Serialize(new
            { State = player.DescribeState(), Contacts = exploration.Knowledge.Contacts,
                Choices = exploration.LastCandidates, Scores = exploration.LastScores,
                Enemies = match.State.Map.Entities.OfType<Building>().Where(building => building.OwnerId == 2 && !building.IsDestroyed)
                    .Select(building => new { building.Id, building.DefinitionId, X = building.Position.X.RawValue >> 32, Y = building.Position.Y.RawValue >> 32, building.HitPoints }),
                Own = match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1 && !unit.IsDestroyed)
                    .Select(unit => new { unit.Id, unit.DefinitionId, X = unit.Position.X.RawValue >> 32, Y = unit.Position.Y.RawValue >> 32, unit.TargetEntityId }) }), passed)
        {
            RallyOutcomes = player.Commander.Managers.OfType<GameAi.AiBotNeon.Managers.Opening.OpeningManager>().Single().Placement?.Learning.Outcomes ?? 0,
            CombatOutcomes = combat.Learning.Experience.Outcomes, EconomicOutcomes = economy.Learning.Experience.Outcomes,
            CancelledEconomicTrials = economy.Learning.CancelledTrials, UrgentEvaluations = combat.UrgentEvaluations,
        };
    }
}
