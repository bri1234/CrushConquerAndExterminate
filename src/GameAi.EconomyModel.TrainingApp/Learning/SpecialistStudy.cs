using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using GameAi.AiBotNeon.Air;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.Composition;
using GameAi.EconomyModel.TrainingApp.Exploration;
using GameAi.EconomyModel.TrainingApp.Placement;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using static GameAi.EconomyModel.TrainingApp.Learning.DecisionTrials;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Measures delivered effects. No reward for queued units, boarding or unused capacity.</summary>
internal sealed record MissionResult(int Tick, int Damage, int DeployedDamage, int AssetHealth,
    int Losses, long Income, long Sustained, int Delivered, int Raids, double? Outcome, ulong Hash)
{
    /// <summary>Scores actual effects relative to a matched start and response.</summary>
    internal double Utility => Outcome.HasValue ? 1000 * (Outcome.Value - .5) :
        (Damage + AssetHealth) / 1000.0 + (Income + Sustained) / 2000.0 - Losses;
}

/// <summary>Compares isolated policies before allowing a combination and leave-one-out trials.</summary>
internal static class SpecialistStudy
{
    private static readonly string[] Roles = ["composition", "economy", "exploration", "placement"];

    /// <summary>Initializes from actor-visible demonstrations. Measured returns are kept separate from teacher preferences.</summary>
    internal static void Run(string output, CancellationToken token)
    {
        var source = NeonModelBundle.LoadEmbedded();
        var starts = Factions.Select((f, i) => new CombatEpisode("camp", f, 53000 + i, 1200, 0)).ToArray();
        var demonstrations = starts.AsParallel().AsOrdered().WithDegreeOfParallelism(3).WithCancellation(token)
            .Select(e => Demonstrate(e, token)).ToArray();
        var schedule = Factions.SelectMany((f, i) => new[] { false, true }.Select(adverse =>
            (episode: new CombatEpisode("camp", f, 53100 + i, 1600, 1), adverse))).ToArray();
        var qualified = new List<string>();
        var timer = Stopwatch.StartNew();
        var baseline = Evaluate("reference", NeonPlayerAiFactory.FactoryId);
        foreach (string role in Roles)
        {
            var pairs = demonstrations.SelectMany(d => d[role]).DistinctBy(ExperienceStore.Digest).ToArray();
            Write(output, role + "-examples.json", pairs);
            if (pairs.Length == 0) throw new InvalidDataException($"No demonstrations for {role}.");
            ObjectiveTrials.Fit(role, output, pairs, token);
            var results = Evaluate(role, Register(role, [role]));
            var deltas = results.Zip(baseline, (r, b) => Credit(role, r, b)).ToArray();
            Write(output, role + "-effects.json", new { Examples = pairs.Length, deltas });
            if (deltas.All(d => d >= 0) && deltas.Any(d => d > .05)) qualified.Add(role);
            Console.WriteLine($"{role} {pairs.Length} examples, mean effect {deltas.Average():F4}");
        }
        var interactions = new List<object>();
        if (qualified.Count >= 2)
        {
            var combined = Evaluate("combined", Register("combined", qualified));
            foreach (var role in qualified)
            {
                string name = "without-" + role;
                var removed = Evaluate(name, Register(name, qualified.Where(r => r != role)));
                interactions.Add(new { role, Differences = combined.Zip(removed, (a, b) => Credit(role, a, b)) });
            }
        }
        Write(output, "specialists.json", new { qualified, interactions, Seconds = timer.Elapsed.TotalSeconds,
            Decision = "development only" });

        /// <summary>Replaces exactly the declared policies and rehashes the manifest before evaluation.</summary>
        string Register(string id, IEnumerable<string> roles)
        {
            string path = Path.Combine(output, id);
            Directory.CreateDirectory(path);
            CombatContinuation.Save(path, source, source.CombatModel!);
            foreach (string role in roles)
                File.Copy(Path.Combine(output, role + ".json"), Path.Combine(path, role + ".json"), true);
            NeonWideModels.Manifest(path);
            PlayerAiCatalog.Register(new LeagueBot("study-" + id, NeonModelBundle.Load(Path.Combine(path, "bundle.json"))));
            return "study-" + id;
        }

        /// <summary>Replays the same independent start under ordinary and reinforced pressure.</summary>
        MissionResult[] Evaluate(string name, string actor)
        {
            var results = schedule.AsParallel().AsOrdered().WithDegreeOfParallelism(4).WithCancellation(token)
                .Select(s =>
                {
                    var trace = new LeagueObserver();
                    var match = Setup(s.episode, actor, trace);
                    return MeasureMission(match, trace, s.episode, s.adverse, token);
                }).ToArray();
            Write(output, name + "-results.json", schedule.Zip(results, (s, r) => new { s.episode, s.adverse, r }));
            return results;
        }
    }

    /// <summary>Rejects inferred production credit until new units inflict damage or a chain actually delivers income.</summary>
    internal static double Credit(string role, MissionResult a, MissionResult b)
    {
        double gain = a.Utility - b.Utility;
        if (gain <= 0 || a.Outcome > b.Outcome) return gain;
        if (role == "composition" && a.DeployedDamage <= b.DeployedDamage) return 0;
        if (role == "economy" && a.Income <= b.Income && a.DeployedDamage <= b.DeployedDamage) return 0;
        return gain;
    }

    /// <summary>Samples real legal menus without changing any choice in the generating match.</summary>
    private static Dictionary<string, List<Preference>> Demonstrate(CombatEpisode episode, CancellationToken token)
    {
        var data = Roles.ToDictionary(r => r, _ => new List<Preference>());
        var match = Setup(episode, NeonPlayerAiFactory.FactoryId, new LeagueObserver());
        var strategy = Manager<StrategyManager>(match);
        var reference = new ReferenceEconomyPolicy();
        strategy.Composition!.DecisionObserver = (observation, menu, _) =>
            Add("composition", menu.Select(c => c.Features).ToArray(), CompositionTeacher.Select(observation, menu));
        Manager<EconomyManager>(match).DecisionObserver = (context, menu, _) =>
        {
            var action = reference.Decide(context).Actions.FirstOrDefault()?.Action;
            int index = Enumerable.Range(0, menu.Count).FirstOrDefault(i => menu[i].Action == action, -1);
            if (index >= 0) Add("economy", menu.Select(c => EconomyFeatureEncoder.Encode(context, c)).ToArray(), index);
        };
        Manager<ExplorationManager>(match).DecisionObserver = (menu, _) =>
            Add("exploration", menu.Select(c => c.Features).ToArray(), ExplorationTeacher.Select(menu));
        Manager<OpeningManager>(match).Placement!.DecisionOverride = (menu, index) =>
        {
            Add("placement", menu.Select(c => c.Features).ToArray(), PlacementTeacher.Select(menu));
            return index;
        };
        Advance(match, episode.MaximumTicks, token);
        Read(match);
        return data;

        /// <summary>Bounds per-policy examples and filters feature-equivalent alternatives and emergency situations.</summary>
        void Add(string role, double[][] menu, int chosen)
        {
            if (strategy.Controller.Current?.IsEmergency == true || menu.Length < 2) return;
            foreach (var other in menu.Where(x => !x.SequenceEqual(menu[chosen])).Take(3))
                if (data[role].Count < 96) data[role].Add(new(menu[chosen], other, .25));
        }
    }

    /// <summary>Provides immediately available factories, a funded opening and nearby oil.</summary>
    private static HeadlessMatch Setup(CombatEpisode e, string actor, LeagueObserver trace)
    {
        var match = Start(e, trace, actor: actor);
        var roles = GameEconomyDefinitions.Capture(e.Faction).Roles;
        match.State.Map.AddEntity(CompositionScenarioSetup.Building(roles[BuildOrderRoles.InfantryFactory], 26, 38, 10001));
        match.State.Map.AddEntity(CompositionScenarioSetup.Building(roles[BuildOrderRoles.PowerStation], 18, 30, 10002));
        match.State.Map.AddEntity(CompositionScenarioSetup.Building(roles[BuildOrderRoles.OilExtractor], 30, 26, 10003));
        match.State.Map.AddEntity(CombatScenarioUnits.Create(roles[BuildOrderRoles.Tanker], 1,
            FixedVector2.FromPixels(25 * 32, 29 * 32), new Guid(10004, 0, 0, new byte[8])));
        match.State.Map.AddEntity(CompositionScenarioSetup.Building(roles[BuildOrderRoles.OilExtractor], 62 + e.MapFamily, 44, 10005, 2));
        return match;
    }

    /// <summary>Tracks original protected assets, delivery, damage and income in the second half separately.</summary>
    internal static MissionResult MeasureMission(HeadlessMatch match, LeagueObserver trace, CombatEpisode e,
        bool adverse, CancellationToken token, Action? change = null)
    {
        var initial = match.State.Map.Entities.Where(x => x.OwnerId == 1).Select(x => x.Id).ToHashSet();
        int deployed = 0;
        trace.DamageBy = (attacker, amount) => { if (!initial.Contains(attacker.Id)) deployed += amount; };
        Advance(match, 160, token);
        change?.Invoke();
        if (adverse && !match.IsComplete) CombatScenario.Reinforce(match, e, 8);
        Advance(match, e.MaximumTicks / 2, token);
        long income = match.State.Production.Players[1].EarnedResources;
        Advance(match, e.MaximumTicks, token);
        var final = Read(match);
        int assets = match.State.Map.Entities.OfType<StructureEntity>().Where(b => initial.Contains(b.Id) && b.OwnerId == 1)
            .Sum(b => b.HitPoints);
        var air = Manager<AirMissionManager>(match);
        if (trace.Conflict || trace.Illegal > 0) throw new InvalidDataException($"Unsafe mission {e.Faction}, adverse={adverse}, rejected={trace.Illegal}, {trace.Violation}.");
        return new(final.Tick, trace.Damage, deployed, assets, final.Losses, final.Earned!.Value,
            final.Earned.Value - income, air.DeliveredUnits + (air.Transport?.Delivered ?? 0), air.CompletedRaids, final.Outcome, final.Hash);
    }
}
