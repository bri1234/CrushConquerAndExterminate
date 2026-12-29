/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;

namespace GameCoreLib.Tests;

/// <summary>Issues only headquarters deployment commands to test the headless command pipeline.</summary>
internal sealed class HeadquartersTestAi(AiPlayerSetup setup) : IPlayerAi
{
    /// <inheritdoc />
    public int PlayerId { get; } = setup.PlayerId;

    /// <inheritdoc />
    public AiSkillProfile Profile { get; } = AiSkillProfile.FromSkill(setup.Skill);

    /// <summary>Deploys the starting headquarters through the regular AI command sink.</summary>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        foreach (AiMobileObservation unit in world.OwnUnitObservations)
        {
            if (AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId))
            {
                commands.DeployHeadquarters(unit.Id);
            }
        }
    }
}
