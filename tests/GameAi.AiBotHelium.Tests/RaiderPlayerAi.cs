/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Globalization;
using GameCoreLib.Ai;

namespace GameAi.AiBotHelium.Tests;

/// <summary>A scripted opponent that sends its units of one definition against one enemy building or unit.</summary>
/// <param name="setup">The player setup.</param>
/// <param name="targetDefinitionId">The definition of the enemy building or unit to attack.</param>
/// <param name="attackerDefinitionId">The definition of the own units that attack.</param>
internal sealed class RaiderPlayerAi(AiPlayerSetup setup, int targetDefinitionId, int attackerDefinitionId) : IPlayerAi
{
    /// <inheritdoc/>
    public int PlayerId => setup.PlayerId;

    /// <inheritdoc/>
    public AiSkillProfile Profile
    {
        get;
    } = AiSkillProfile.FromSkill(setup.Skill);

    /// <summary>Sends every idle attacker against the first enemy building, or else unit, of the target definition.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        AiMapSnapshot snapshot = world.CreateMapSnapshot(ignoreFogOfWar: true);
        Guid? target = snapshot.Structures
            .Where(structure => structure.Relationship == AiPlayerRelationship.Enemy && structure.DefinitionId == targetDefinitionId)
            .OrderBy(structure => structure.Id)
            .Select(structure => (Guid?)structure.Id)
            .FirstOrDefault() ?? snapshot.MobileUnits
            .Where(unit => unit.Relationship == AiPlayerRelationship.Enemy && unit.DefinitionId == targetDefinitionId && unit.HitPoints > 0)
            .OrderBy(unit => unit.Id)
            .Select(unit => (Guid?)unit.Id)
            .FirstOrDefault();
        Guid[] idle = world.OwnUnitObservations
            .Where(unit => unit.DefinitionId == attackerDefinitionId && unit.PendingActionKind is null && unit.TargetEntityId is null)
            .Select(unit => unit.Id)
            .ToArray();
        if (target is Guid targetId && idle.Length > 0)
        {
            commands.AttackGroup(idle, targetId);
        }
    }
}

/// <summary>Creates <see cref="RaiderPlayerAi"/>; the configuration is "target definition:attacker definition".</summary>
internal sealed class RaiderPlayerAiFactory : IPlayerAiFactory
{
    /// <summary>The factory identifier.</summary>
    public const string FactoryId = "helium-test-raider";

    /// <inheritdoc/>
    public string Id => FactoryId;

    /// <inheritdoc/>
    public string DisplayName => "Raider";

    /// <summary>Creates a raider.</summary>
    /// <param name="setup">The player setup.</param>
    /// <param name="configurationId">The target and attacker definitions, separated by a colon.</param>
    /// <returns>The raider.</returns>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(configurationId);

        string[] parts = configurationId.Split(':');
        return new RaiderPlayerAi(setup, int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    /// <summary>Creates the selection of a raider.</summary>
    /// <param name="targetDefinitionId">The definition of the enemy building or unit to attack.</param>
    /// <param name="attackerDefinitionId">The definition of the own units that attack.</param>
    /// <returns>The selection for a player setup.</returns>
    public static PlayerAiSelection Select(int targetDefinitionId, int attackerDefinitionId) =>
        new(FactoryId, string.Create(CultureInfo.InvariantCulture, $"{targetDefinitionId}:{attackerDefinitionId}"));
}
