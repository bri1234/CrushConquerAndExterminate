using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.Game;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Production;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Collects evaluator-only force composition, damage and army size on the training round.</summary>
internal static class ForceReview
{
    /// <summary>Reads simulation outcomes after decisions and never injects them into either player.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--bundle", "--seconds"], "--output", "--bundle");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        string path = options["--output"];
        var source = NeonModelBundle.LoadEmbedded();
        var model = NeonModelBundle.Load(options["--bundle"]);
        var builds = NeonLeague.Register(source, source, model);
        ExperimentDirectory.Create(path);
        Write(path, "inputs.json", new { builds, model.Id });
        foreach (var faction in Factions)
        {
            var definitions = GameEconomyDefinitions.Capture(faction);
            var units = definitions.Products.Values.Where(p => ArmyCapabilities.IsCombatUnit(p.Id)).Select(p =>
            {
                var definition = CombatDefinitionCatalog.Get(p.Id);
                var unit = UnitDefinitionCatalog.Get(p.Id);
                return new { p.Id, p.Name, unit.Kind, p.Cost, p.ProducerId, p.RequiredLevel, p.RequiredWeaponsLevel,
                    unit.MaximumHitPoints, definition.MaximumRangeInPixels, definition.ReloadTicks };
            });
            Write(path, $"{faction}.json", units);
        }

        Parallel.ForEach(CampaignStudy.Schedule().Take(2), new ParallelOptions
            { MaxDegreeOfParallelism = 2, CancellationToken = limit.Token }, item =>
        {
            var trace = new LeagueObserver();
            var match = NeonLeague.Create(item, item.Seed % 2 == 1, "current", trace);
            var combat = DecisionTrials.Manager<CombatManager>(match);
            var exploration = DecisionTrials.Manager<ExplorationManager>(match);
            var actions = new List<object>();
            combat.DecisionObserver = (menu, index) =>
            {
                var c = menu[index];
                actions.Add(new { match.CurrentTick, c.Action, Units = combat.ClaimedUnits.Count, Scouts = exploration.ClaimedUnits.Count,
                    Power = c.Features[CombatFeatures.LocalPowerShare], Distance = c.Features[CombatFeatures.TravelDistance] });
            };
            for (int tick = 1000; tick <= item.Ticks && !match.IsComplete; tick += 1000)
            {
                Advance(match, tick, limit.Token);
                var position = DecisionTrials.Read(match);
                var troops = match.State.Map.Entities.OfType<MobileEntity>().Where(u => !u.IsDestroyed)
                    .GroupBy(u => (u.OwnerId, u.DefinitionId)).Select(g => new { g.Key.OwnerId, g.Key.DefinitionId,
                        Count = g.Count(), Health = g.Sum(u => u.HitPoints) });
                if (trace.Conflict || trace.Illegal != 0) throw new InvalidDataException("Unsafe diagnostic replay.");
                Write(path, $"{item.Seed}-{tick}.json", new { position.Tick, position.Hash, position.Kills,
                    position.Losses, position.Earned, position.EnemyEarned, trace.Damage, troops, actions });
                actions.Clear();
            }
        });
    }
}
