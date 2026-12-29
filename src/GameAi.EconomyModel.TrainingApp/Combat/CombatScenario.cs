using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameAi.EconomyModel.TrainingApp.Combat;

/// <summary>Runs real-engine exercises through the same combat manager and ordinary Neon factory.</summary>
internal sealed class CombatScenario : IPlayerAiFactory
{
    private NeuralCombatModel _model = null!;
    private NeonModelBundle _bundle = null!;
    private bool _opening;
    public string Id { get; } = "neon-combat-training-" + Guid.NewGuid().ToString("N");
    public string DisplayName => "Neon combat training";

    /// <summary>Registers an isolated factory without replacing ordinary Neon.</summary>
    internal CombatScenario() => PlayerAiCatalog.Register(this);

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => _opening
        ? new NeonPlayerAiFactory(_bundle).Create(setup, configurationId)
        : new CombatTrainingPlayer(setup, _model);

    /// <summary>Runs a registered episode, collecting labels only when explicitly requested.</summary>
    internal CombatRunResult Run(CombatEpisode episode, NeuralCombatModel model, NeonModelBundle bundle,
        bool teacher, List<RankingImitationSample>? samples, CancellationToken token,
        Action<IReadOnlyList<CombatChoice>, int>? observe = null)
    {
        _model = model;
        _bundle = bundle;
        _opening = episode.Kind == "opening";
        var level = CreateLevel(episode);
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [ new HeadlessPlayerSetup(1, episode.Faction, 1, aiSelection: new(Id)), new HeadlessPlayerSetup(2, episode.Faction, 2) ])
        {
            Resources = 22000, RandomSeed = episode.Seed, FogOfWarMode = MultiplayerFogOfWarMode.Off,
            StartingForce = _opening ? HeadlessStartingForce.Standard : HeadlessStartingForce.DeployedBase,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        });
        // Nonstandard starting forces replace owned map entities; restore the registered tactical troops afterwards.
        foreach (var unit in level.Map.Entities.OfType<MobileEntity>())
            match.State.Map.AddEntity(CombatScenarioUnits.Create(unit.DefinitionId, unit.OwnerId, unit.Position, unit.Id));
        if (episode.Kind is "economic" or "endgame")
        {
            int id = GameEconomyDefinitions.Capture(episode.Faction).Roles[BuildOrderRoles.PowerStation];
            match.State.Map.AddEntity(CompositionScenarioSetup.Building(id,
                episode.Kind == "endgame" ? 12 : 65, episode.Kind == "endgame" ? 104 : 44, 8000, 2));
        }
        if (!_opening && match.State.Map.Entities.OfType<MobileEntity>().Count(unit => unit.OwnerId == 1) < 4)
            throw new InvalidOperationException("The registered tactical force was not inserted.");
        var player = match.ComputerPlayers.Single();
        var manager = player is NeonPlayerAi neon ? neon.Commander.Managers.OfType<CombatManager>().Single()
            : ((CombatTrainingPlayer)player).Manager;
        manager.TrainingPolicy = teacher ? CombatTeacher.Select : null;
        // Checkpoint selection measures the network itself; online adaptation is assessed separately.
        manager.Learning.Experience.Enabled = false;
        var actions = new Dictionary<string, int>();
        int? attackTick = null, defenseTick = null, retreatTick = null;
        double? previousShare = null;
        var balanceChanges = new List<BalanceChange>();
        IReadOnlyList<CombatChoice>? initialChoices = null;
        int initialSelection = -1;
        using var decisions = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        manager.DecisionObserver = (choices, selected) =>
        {
            observe?.Invoke(choices, selected);
            if (initialChoices is null) { initialChoices = choices; initialSelection = selected; }
            decisions.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { Tick = match.CurrentTick, Selected = selected,
                Choices = choices.Select(choice => new { choice.Action, choice.Target,
                    X = choice.Destination.X.RawValue, Y = choice.Destination.Y.RawValue, choice.Features }), Scores = manager.LastScores }));
            var action = choices[selected].Action;
            if (episode.Kind is "reengage" or "ambush")
            {
                double share = choices[selected].Features[CombatFeatures.LocalPowerShare];
                balanceChanges.Add(new(match.CurrentTick, share, share - (previousShare ?? share), action));
                previousShare = share;
            }
            string name = action.ToString();
            actions[name] = actions.GetValueOrDefault(name) + 1;
            if (action is CombatAction.AttackUnit or CombatAction.AttackStructure) attackTick ??= match.CurrentTick;
            if (action == CombatAction.Defend) defenseTick ??= match.CurrentTick;
            if (action == CombatAction.Retreat) retreatTick ??= match.CurrentTick;
            if (samples is not null && choices.Count > 1)
                samples.Add(new RankingImitationSample(choices.Select(choice => choice.Features).ToArray(), CombatTeacher.Select(choices)));
        };
        var initial = match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1 &&
            (unit.Position.X.RawValue >> Fixed64.FractionalBits) > 35 * 32).ToDictionary(unit => unit.Id, unit => unit.Position);
        double retreatDistance = 0;
        while (!match.IsComplete && match.CurrentTick < episode.MaximumTicks)
        {
            token.ThrowIfCancellationRequested();
            if (episode.Kind == "ambush" && match.CurrentTick == 240)
            {
                Reinforce(match, episode, 28);
            }
            if (episode.Kind == "reengage" && match.CurrentTick == 400)
            {
                // Simulate the withdrawal of the opposing reinforcement wave, leaving a vulnerable rear guard.
                foreach (var unit in match.State.Map.Entities.OfType<MobileEntity>().Where(unit =>
                    unit.OwnerId == 2 && unit.Id != new Guid(2000, 1, 1, new byte[8]) &&
                    (unit.Position.X.RawValue >> Fixed64.FractionalBits) < 75 * 32))
                    unit.ApplyDamage(unit.HitPoints);
            }
            match.AdvanceTick();
            if (retreatTick is not null && match.CurrentTick % 80 == 0)
            {
                var moving = match.State.Map.Entities.OfType<MobileEntity>().Where(unit => initial.ContainsKey(unit.Id) && !unit.IsDestroyed).ToArray();
                if (moving.Length > 0)
                    retreatDistance = Math.Max(retreatDistance, moving.Average(unit =>
                        (initial[unit.Id].X.RawValue - unit.Position.X.RawValue) / (double)(1L << Fixed64.FractionalBits) / 32));
            }
        }
        return new(episode, match.CreateResult(), actions, manager.RejectedCommands, manager.AcceptedCommands,
            manager.StalledTargets, retreatDistance, attackTick, defenseTick, retreatTick, initialChoices ?? [], initialSelection, Convert.ToHexString(decisions.GetHashAndReset()))
        { BalanceChanges = balanceChanges };
    }

    /// <summary>Adds the registered ambush wave without revealing its arrival to the controller.</summary>
    internal static void Reinforce(HeadlessMatch match, CombatEpisode episode, int count)
    {
        int infantry = GameEconomyDefinitions.Capture(episode.Faction).Roles[BuildOrderRoles.InfantryType1];
        var front = match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1 && !unit.IsDestroyed)
            .OrderByDescending(unit => unit.Position.X.RawValue).First();
        int x = (int)(front.Position.X.RawValue >> Fixed64.FractionalBits) / 32;
        int y = (int)(front.Position.Y.RawValue >> Fixed64.FractionalBits) / 32;
        for (int index = 0; index < count; index++)
            match.State.Map.AddEntity(CombatScenarioUnits.Create(infantry, 2,
                FixedVector2.FromPixels((x + 5 + index % 4) * 32, (y + index / 4 - 3) * 32),
                new Guid(9000 + index, 1, 1, new byte[8])));
    }

    /// <summary>Creates independent seed-dependent exercises, with no script information exposed to the actor.</summary>
    internal static GameLevel CreateLevel(CombatEpisode episode)
    {
        var random = new Random(episode.Seed);
        int shift = random.Next(-2, 3);
        var level = new GameLevel(new GameMap(112 + episode.MapFamily * 8, 112 + episode.MapFamily * 8));
        foreach (var (x, y) in new[] { (20, 20), (86 + episode.MapFamily * 2, 86 - episode.MapFamily * 4) })
        {
            level.AddStartPosition(new StartPosition { PosX = x * 32, PosY = y * 32 });
            level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((x + 10) * 32, (y + 6) * 32), 0, 16,
                new Guid(x, 0, 0, new byte[8])));
        }
        if (episode.Kind == "opening") return level;
        var definitions = GameEconomyDefinitions.Capture(episode.Faction);
        int infantry = definitions.Resolve(BuildOrderRoles.InfantryType1)!.Id;
        int ownCount = episode.Kind == "endgame" ? 25 : episode.Kind is "retreat" or "reengage" ? 2 : episode.Kind is "camp" or "mixed" ? 20 : 12;
        int enemyCount = episode.Kind is "retreat" or "reengage" ? 28 : 3;
        for (int i = 0; i < ownCount; i++)
            Add(1, i, episode.Kind == "endgame" ? 12 : episode.Kind == "defense" ? 28 : 44,
                episode.Kind == "endgame" ? 88 : episode.Kind == "defense" ? 30 : 46);
        if (episode.Kind is not ("camp" or "endgame"))
            for (int i = 0; i < enemyCount; i++)
                Add(2, i, episode.Kind == "defense" ? 30 : 56 + shift, episode.Kind == "defense" ? 20 : 46);
        return level;

        /// <summary>Creates stable entity identities so independent runs have identical simulation hashes.</summary>
        void Add(int owner, int index, int x, int y)
        {
            int definition = episode.Kind == "mixed" && index % 3 == 0 ? definitions.Roles[BuildOrderRoles.VehicleType1] : infantry;
            if (episode.Kind == "endgame" && index % 3 == 0) definition = definitions.Roles[BuildOrderRoles.InfantryType2];
            if (episode.Kind == "air") definition = owner == 2 ? definitions.Roles[BuildOrderRoles.AircraftType1]
                : GameAi.AiBotNeon.Composition.ArmyCapabilities.AirDefense(definitions)!.Id;
            var unit = CombatScenarioUnits.Create(definition, owner, FixedVector2.FromPixels((x + index % 4 * 2) * 32, (y + index / 4 * 2) * 32),
                new Guid(owner * 1000 + index, 1, 1, new byte[8]));
            level.Map.AddEntity(unit);
        }
    }
}
