using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using GameAi.AiBotNeon.Air;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using static GameAi.EconomyModel.TrainingApp.Learning.DecisionTrials;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Compares ordinary and coordinated policy sequences without exposing fixture metadata to the actor.</summary>
internal static class MissionStudy
{
    /// <summary>Freezes paired starts and response timing before observing a result.</summary>
    internal static void Run(string output, string? only, CancellationToken token)
    {
        var schedule = (from kind in new[] { "oil", "raid", "transport" }
            where only == null || only == kind
            from faction in Factions from adverse in new[] { false, true }
            select new { kind, faction, adverse }).ToArray();
        if (schedule.Length == 0) throw new ArgumentException("Expected oil, raid or transport.");
        var rows = schedule.AsParallel().AsOrdered().WithDegreeOfParallelism(4).WithCancellation(token).Select(item =>
        {
            var e = new CombatEpisode(item.kind == "oil" ? "camp" : "stall", item.faction,
                57000 + Array.IndexOf(Factions, item.faction) + (item.kind == "oil" ? 0 : 20),
                item.kind == "oil" ? 1400 : 2400, 1);
            var baseline = Play(e, item.kind, item.adverse, false, token);
            var coordinated = Play(e, item.kind, item.adverse, true, token);
            var held = item.kind == "oil" ? Play(e, item.kind, item.adverse, true, token, hold: true) : null;
            double? switchGain = held == null || !coordinated.Switched ? null :
                coordinated.Outcome.Utility - held.Outcome.Utility;
            double gain = coordinated.Outcome.Utility - baseline.Outcome.Utility;
            bool effective = item.kind switch
            {
                "raid" => coordinated.RaidDamage > 0,
                "transport" => coordinated.PassengerDamage > 0,
                _ => coordinated.Outcome.Damage > 0 && coordinated.Destroyed > 0
            };
            var row = new { item, baseline, coordinated, held, switchGain, gain, effective };
            Write(output, $"{item.kind}-{item.faction}-{item.adverse}.json", row);
            Console.WriteLine($"{item.kind} {item.faction} pressure={item.adverse} gain={gain:F3} effective={effective} switched={coordinated.Switched}");
            return row;
        }).ToArray();
        Write(output, "missions.json", new { rows, Effective = rows.Where(r => r.effective).Select(r => r.item.kind).Distinct(),
            Factions = rows.GroupBy(r => r.item.faction).Select(g => new { Faction = g.Key, Gain = g.Average(r => r.gain) }) });
    }

    /// <summary>Stores credit only for witnessed aircraft damage and attacks by actually unloaded passengers.</summary>
    private sealed record Sequence(MissionResult Outcome, int RaidDamage, int PassengerDamage, int Destroyed,
        bool Switched, int? SwitchTick, ObjectiveCoordinator.Proposal[] Proposals, ObjectiveCoordinator.Proposal[] Plans);

    /// <summary>Changes one visible target's health after commitment, or starts across an impassable ridge.</summary>
    private static Sequence Play(CombatEpisode e, string kind, bool adverse, bool adaptive, CancellationToken token, bool hold = false)
    {
        var trace = new LeagueObserver();
        var match = Start(e, trace);
        var definitions = GameEconomyDefinitions.Capture(e.Faction);
        var fields = new List<StructureEntity>();
        var air = Manager<AirMissionManager>(match);
        var combat = Manager<CombatManager>(match);
        var explorer = Manager<ExplorationManager>(match);
        var coordinator = new ObjectiveCoordinator();
        if (adaptive) coordinator.Attach(Manager<StrategyManager>(match), explorer, combat, air);
        if (kind == "oil")
        {
            for (int i = 0; i < 2; i++)
            {
                var field = CompositionScenarioSetup.Building(definitions.Roles[BuildOrderRoles.OilExtractor],
                    63, 39 + i * 12, 8700 + i, 2);
                match.State.Map.AddEntity(field);
                fields.Add(field);
            }
        }
        else
        {
            int product = definitions.Products.Keys.Where(id => UnitDefinitionCatalog.TryGet(id, out var u) &&
                u.Kind == ProductionProductKind.Aircraft && (kind == "transport" ? u.TransportCapacity > 0 :
                ArmyCapabilities.IsCombatUnit(id) && CombatDefinitionCatalog.Get(id).WeaponIds.Select(WeaponCatalog.Get)
                    .Any(w => GameCoreLib.Ai.AiCombatBalance.Current.GetBaseDamage(w.WeaponId, DamageClass.Building) > 0 && !w.Flags.HasFlag(WeaponFlags.AirTargetsOnly))))
                .Order().First();
            Add(product, 25, 30, 0);
            if (kind == "raid") Add(product, 30, 30, 1);
            for (int i = 0; i < 6; i++) Add(definitions.Roles[BuildOrderRoles.InfantryType1], 24 + i * 2, 34, 20 + i);
        }
        Guid? before = null, weakened = null;
        int? switchTick = null;
        combat.DecisionObserver = (choices, i) =>
        {
            if (match.CurrentTick < 160) before = choices[i].Target;
            else if (before.HasValue && weakened.HasValue && choices[i].Target == weakened && before != weakened)
                switchTick ??= match.CurrentTick;
        };
        if (hold)
        {
            // Counterfactual control. Keep the prior target only while the same attack remains legal.
            var select = combat.DecisionOverride!;
            combat.DecisionOverride = (choices, i) =>
            {
                if (match.CurrentTick < 160 || before == null) return select(choices, i);
                if ((choices[i].ContinuedAction ?? choices[i].Action) is CombatAction.Retreat or CombatAction.Defend ||
                    Manager<StrategyManager>(match).Controller.Current?.IsEmergency == true) return i;
                int original = Enumerable.Range(0, choices.Count).FirstOrDefault(index =>
                    choices[index].Target == before && choices[index].Action == CombatAction.AttackStructure, -1);
                return original >= 0 ? original : select(choices, i);
            };
        }
        var result = SpecialistStudy.MeasureMission(match, trace, e, adverse, token, () =>
        {
            if (fields.Count == 0) return;
            var target = fields[0];
            weakened = target.Id;
            target.ApplyDamage(Math.Max(0, target.HitPoints - 150));
        });
        return new(result, trace.RaidDamage, trace.PassengerDamage, fields.Count(f => f.IsDestroyed),
            switchTick.HasValue, switchTick, coordinator.Proposals.ToArray(), coordinator.Sequence.ToArray());

        /// <summary>Uses the faction's normal aircraft or passenger definition and deterministic identities.</summary>
        void Add(int product, int x, int y, int id) => match.State.Map.AddEntity(CombatScenarioUnits.Create(product, 1,
            FixedVector2.FromPixels(x * 32, y * 32), new Guid(12000 + id, 1, 0, new byte[8])));
    }
}
