/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using System.Runtime.CompilerServices;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;

namespace GameRecordingLib.Tests;

/// <summary>
/// A computer player that deploys its headquarters and oil extractor, explains the headquarters, and
/// describes its state.
/// </summary>
/// <param name="setup">The controlled lobby slot.</param>
internal sealed class DeployingTestAi(AiPlayerSetup setup) : IPlayerAi, IAiStateSource
{
    private int _deployOrders;

    /// <inheritdoc />
    public int PlayerId { get; } = setup.PlayerId;

    /// <inheritdoc />
    public AiSkillProfile Profile { get; } = AiSkillProfile.FromSkill(setup.Skill);

    /// <summary>Deploys the starting headquarters and oil extractor and explains the headquarters order.</summary>
    /// <param name="world">The situation of the decision.</param>
    /// <param name="commands">The command sink of the decision.</param>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        foreach (AiMobileObservation unit in world.OwnUnitObservations)
        {
            if (AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId) &&
                commands.DeployHeadquarters(unit.Id).Accepted)
            {
                _deployOrders++;
                world.Decisions.Record("DeployingTestAi", "DeployHeadquarters", "the test deploys at once", unit.Id);
            }

            if (AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId) &&
                unit.PendingActionKind is null &&
                world.VisibleOilPatchObservations.FirstOrDefault(patch => !patch.IsOccupied) is { } source &&
                commands.DeployOilExtractor(unit.Id, source.Id).Accepted)
            {
                _deployOrders++;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<AiStateEntry> DescribeState() =>
        [new AiStateEntry("DeployingTestAi", "Orders", new Dictionary<string, object?> { ["deploy"] = _deployOrders })];
}

/// <summary>Creates <see cref="DeployingTestAi"/> players.</summary>
internal sealed class DeployingTestAiFactory : IPlayerAiFactory
{
    /// <summary>The catalog identifier of the test player.</summary>
    internal const string FactoryId = "test-recording";

    /// <inheritdoc />
    public string Id => FactoryId;

    /// <inheritdoc />
    public string DisplayName => "Recording test player";

    /// <inheritdoc />
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new DeployingTestAi(setup);

    /// <summary>Registers the test player once when the assembly is loaded.</summary>
    [ModuleInitializer]
    internal static void Register() => PlayerAiCatalog.Register(new DeployingTestAiFactory());
}
