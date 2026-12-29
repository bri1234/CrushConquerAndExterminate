using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Numerics;
using GameCoreLib.Entity;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Pairs a terminal label with pre-terminal player views, never the evaluator's hidden counters.</summary>
internal sealed record StageGame(LeagueCase Case, string Stage, float[][] Inputs, double? Result, ulong Hash);

/// <summary>Uses short, initialized positions to sample economic and combat stages without long idle prefixes.</summary>
internal static class StageGames
{
    /// <summary>Keeps all starts of a map family together and varies the controller and local advantage.</summary>
    internal static LeagueCase Case(int i)
    {
        int family = i / 36;
        return new(2000000 + i, Factions[i % 3], Factions[i / 3 % 3],
            new[] { "argon", "helium", "previous" }[(i / 3 + i % 3) % 3], family, false, i % 5 == 0,
            i % 4 == 1 ? 3 : 5, i / 9 % 4 == 2 ? 500 : 8000, 1000, true);
    }

    /// <summary>Alternates superior forces between sides. Completed games alone contribute labels.</summary>
    internal static StageGame Play(int i, CancellationToken token)
    {
        var item = Case(i);
        int stage = i / 9 % 4;
        var trace = new LeagueObserver();
        var match = NeonLeague.Create(item, false, NeonPlayerAiFactory.FactoryId, trace, spacing: 9 + item.Family * 3);
        int favored = 1 + (i % 36 % 2);
        for (int owner = 1; owner <= 2; owner++)
        {
            var definitions = GameEconomyDefinitions.Capture(owner == 1 ? item.Own : item.Enemy);
            int x = owner == 1 ? 22 : 31 + item.Family * 3;
            int dir = owner == 1 ? -1 : 1;
            if (stage < 3)
            {
                string[] buildings = stage switch
                {
                    0 => [BuildOrderRoles.Headquarters],
                    1 => [BuildOrderRoles.PowerStation, BuildOrderRoles.OilExtractor],
                    _ => [BuildOrderRoles.InfantryFactory]
                };
                for (int j = 0; j < buildings.Length; j++)
                {
                    var building = CompositionScenarioSetup.Building(definitions.Roles[buildings[j]], x + dir * 4,
                        19 + 8 * j, 10000 + owner * 10 + j, owner);
                    if (stage == 2) building.ApplyDamage(building.HitPoints * 3 / 4);
                    else if (i % 3 != 0) building.ApplyDamage(building.HitPoints * 9 / 10);
                    match.State.Map.AddEntity(building);
                }
                if (stage == 1)
                {
                    match.State.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((x + dir * 4) * 32, 27 * 32),
                        0, 16, new Guid(10030 + owner, 1, 1, new byte[8])));
                    Add(BuildOrderRoles.Tanker, 0, x + dir * 2, 26);
                }
            }
            if (owner == favored)
                for (int n = 1; n <= (stage < 2 ? 10 : 6); n++)
                    Add(n % 2 == 0 ? BuildOrderRoles.VehicleType1 : BuildOrderRoles.InfantryType2, n,
                        x - dir * (n % 3), 16 + n);

            /// <summary>Assigns stable identities to scenario units.</summary>
            void Add(string role, int n, int column, int row) => match.State.Map.AddEntity(CombatScenarioUnits.Create(
                definitions.Roles[role], owner, FixedVector2.FromPixels(column * 32, row * 32),
                new Guid(11000 + n + owner * 20, 0, 1, new byte[8])));
        }
        var frames = new List<float[]>();
        var history = new VisibleTrends(item.Fog);
        for (int tick = 20; tick <= item.Ticks && !match.IsComplete; tick += 40)
        {
            Advance(match, tick, token);
            if (!match.IsComplete) frames.Add(history.Encode(DecisionTrials.Read(match)));
        }
        Advance(match, item.Ticks, token);
        var end = DecisionTrials.Read(match);
        if (trace.Conflict || trace.Illegal != 0) throw new InvalidDataException("Unsafe stage game.");
        return new(item, new[] { "opening", "economy", "recovery", "late attack" }[stage], frames.ToArray(), end.Outcome, end.Hash);
    }
}
