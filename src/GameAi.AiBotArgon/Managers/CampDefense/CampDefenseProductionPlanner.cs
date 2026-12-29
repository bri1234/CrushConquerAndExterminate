/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Units;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Ranks currently producible defenders by their strength per cost against the expected enemies.</summary>
/// <remarks>
/// During an attack the visible enemies decide. Otherwise the enemy unit types seen during the match
/// stand in for the next attack, so the defense prepares, for example, air defense before the first
/// aircraft reaches the camp. The ranking itself is <see cref="UnitChoice.RankPerCost"/>: one unit's strength per
/// price, because the camp's demand counts defenders.
/// </remarks>
internal static class CampDefenseProductionPlanner
{
    /// <summary>How much more strength per cost an upgrade has to unlock, in percent of the best unit now.</summary>
    private const int UpgradeGainPercent = 125;

    /// <summary>Chooses for every kind of producer the defender whose weapons best answer the observed or expected enemies.</summary>
    /// <param name="context">The current decision, production availability, and enemy types seen in the match.</param>
    /// <param name="threats">The currently active camp threats.</param>
    /// <param name="defenders">The current defenders, used to judge the share of air defense.</param>
    /// <param name="strongEnemyIds">The strong enemies of the threats, such as bunker rewards, or null without any.</param>
    /// <returns>
    /// Producible units ordered by strength per cost, at most one per kind of producer, or an empty
    /// list when no useful unit is unlocked.
    /// </returns>
    /// <remarks>
    /// Against a strong enemy the damage per price after its armor decides, weighed by the shots the enemy needs for
    /// a fighter (<see cref="UnitChoice.RankAgainstStrong"/>). The strength per cost made the cheapest infantry the
    /// first choice against a bunker reward, because a reward deals a quarter of its damage to infantry; yet it
    /// destroys about five defenders of any kind per volley.
    /// </remarks>
    internal static IReadOnlyList<UnitCandidate> Select(DecisionContext context,
        IReadOnlyDictionary<int, CampSectorThreat> threats, IReadOnlyList<AiMobileObservation> defenders,
        IReadOnlySet<Guid>? strongEnemyIds = null)
    {
        EnemyKind[] strong = strongEnemyIds is { Count: > 0 } ? VisibleEnemies(threats, strongEnemyIds) : [];
        if (strong.Length > 0)
        {
            return [.. UnitChoice.RankAgainstStrong(context.World, strong).Select(product => new UnitCandidate(product))];
        }

        EnemyKind[] enemies = VisibleEnemies(threats);
        bool needsGround = threats.Values.Any(threat => threat.GroundPower > 0);
        if (enemies.Length == 0)
        {
            enemies = UnitChoice.SeenEnemies(context.WorldModel);
            needsGround = true;
        }

        return UnitChoice.RankPerCost(context.World, enemies, needsGround, defenders);
    }

    /// <summary>Chooses the factory whose upgrade leads to a fighter clearly stronger per cost than any now.</summary>
    /// <param name="context">The current decision and production availability.</param>
    /// <param name="enemies">The enemies the fighters prepare for.</param>
    /// <param name="maximumLevel">The highest factory level the upgrade may reach, from the match and the skill level.</param>
    /// <returns>
    /// The operational factory to upgrade and the fighter its higher level unlocks, or null when no upgrade up to
    /// <paramref name="maximumLevel"/> unlocks a quarter more strength per cost than the best fighter buildable now.
    /// </returns>
    /// <remarks>
    /// The opening upgrades only the vehicle factory, while for example the Remnants' first barracks level unlocks
    /// the infantry that is the strongest defender per cost against vehicles. Each call asks for one level; the next
    /// call asks again until the factory reaches the fighter's level.
    /// </remarks>
    internal static (AiStructureObservation Factory, ProductionDefinition Fighter)? SelectUpgrade(
        DecisionContext context, IReadOnlyList<EnemyKind> enemies, int maximumLevel) =>
        SelectUpgrade(context, product => UnitChoice.ValuePerCost(product, enemies), maximumLevel, nextLevelOnly: false);

    /// <summary>Chooses the factory whose upgrade leads to a fighter clearly better per cost against strong enemies.</summary>
    /// <param name="context">The current decision and production availability.</param>
    /// <param name="enemies">The strong enemies, such as bunker rewards.</param>
    /// <param name="maximumLevel">The highest factory level the upgrade may reach.</param>
    /// <returns>The factory to upgrade and the fighter it unlocks, or null.</returns>
    /// <remarks>
    /// The fighters are rated as <see cref="UnitChoice.RankAgainstStrong"/> rates them. The Ashborn's Rioter of the
    /// first barracks level brings five times the Berzerker's damage per price to a Guard Droid. Only fighters of a
    /// factory's next level count, so that a reward does not lead the camp through every level of a factory.
    /// </remarks>
    internal static (AiStructureObservation Factory, ProductionDefinition Fighter)? SelectUpgradeAgainstStrong(
        DecisionContext context, IReadOnlyList<EnemyKind> enemies, int maximumLevel) =>
        SelectUpgrade(context, product => UnitChoice.DuelValuePerCost(product, enemies), maximumLevel,
            nextLevelOnly: true);

    /// <summary>Chooses the factory whose upgrade unlocks a fighter a quarter more valuable per cost than any now.</summary>
    private static (AiStructureObservation Factory, ProductionDefinition Fighter)? SelectUpgrade(
        DecisionContext context, Func<ProductionDefinition, long> valuePerCost, int maximumLevel, bool nextLevelOnly)
    {
        long bestNow = 0;
        (AiStructureObservation Factory, ProductionDefinition Fighter, long Value)? bestLocked = null;
        foreach (ProductionDefinition product in UnitChoice.Fighters(context.World.Faction))
        {
            AiStructureObservation? factory = context.World.OwnStructureObservations
                .Where(structure => structure.DefinitionId == product.ProducerDefinitionId &&
                    structure.State == StructureState.Operational)
                .OrderByDescending(structure => structure.UpgradeLevel)
                .ThenBy(structure => structure.Id)
                .FirstOrDefault();
            if (factory is null || product.RequiredUpgradeLevel > maximumLevel ||
                nextLevelOnly && product.RequiredUpgradeLevel > factory.UpgradeLevel + 1)
            {
                continue;
            }

            long value = valuePerCost(product);
            if (factory.UpgradeLevel >= product.RequiredUpgradeLevel)
            {
                bestNow = Math.Max(bestNow, value);
            }
            else if (value > (bestLocked?.Value ?? 0))
            {
                bestLocked = (factory, product, value);
            }
        }

        return bestLocked is { } locked && locked.Value * 100 >= bestNow * UpgradeGainPercent
            ? (locked.Factory, locked.Fighter)
            : null;
    }

    /// <summary>Gets the visible enemy units and armed structures of all threats.</summary>
    /// <param name="threats">The camp's threats.</param>
    /// <returns>One enemy kind per visible enemy.</returns>
    internal static EnemyKind[] VisibleEnemies(IReadOnlyDictionary<int, CampSectorThreat> threats)
    {
        var enemies = new List<EnemyKind>(VisibleEnemies(threats, enemyIds: null));
        foreach (AiStructureObservation structure in threats.Values
            .SelectMany(threat => threat.VisibleStructures)
            .DistinctBy(structure => structure.Id))
        {
            if (CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? combat))
            {
                enemies.Add(new EnemyKind(combat, false, 1));
            }
        }

        return [.. enemies];
    }

    /// <summary>Gets the visible enemy units of all threats, or only those with the given identifiers.</summary>
    /// <param name="threats">The camp's threats.</param>
    /// <param name="enemyIds">The enemies to include, or null for all of them.</param>
    /// <returns>One enemy kind per included enemy unit.</returns>
    private static EnemyKind[] VisibleEnemies(IReadOnlyDictionary<int, CampSectorThreat> threats,
        IReadOnlySet<Guid>? enemyIds)
    {
        var enemies = new List<EnemyKind>();
        foreach (AiMobileObservation enemy in threats.Values
            .SelectMany(threat => threat.VisibleEnemies)
            .DistinctBy(enemy => enemy.Id)
            .Where(enemy => enemyIds is null || enemyIds.Contains(enemy.Id)))
        {
            if (CombatLoadoutResolver.TryResolve(enemy.DefinitionId, enemy.PrototypeConfigurationWord,
                    out CombatDefinition? combat))
            {
                enemies.Add(new EnemyKind(combat, enemy.IsAirborne, 1));
            }
        }

        return [.. enemies];
    }
}
