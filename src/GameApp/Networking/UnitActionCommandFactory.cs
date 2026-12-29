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

using GameCoreLib.Actions;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;

namespace GameApp.Networking;

/// <summary>
/// Turns one prepared unit action into the deterministic command of one actor.
/// </summary>
/// <remarks>
/// This is the single place that knows which actions can be ordered. It used to be two: a list
/// of accepted kinds and a separate mapping next to it, and an action added to only one of them
/// was dropped without a trace on its way to the simulation.
/// </remarks>
internal static class UnitActionCommandFactory
{
    /// <summary>
    /// Creates the command one actor executes for a prepared action.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="actorId">The unit that carries out the action.</param>
    /// <param name="action">The prepared action.</param>
    /// <returns>The command, or <see langword="null"/> when the action is not an order.</returns>
    internal static GameCommand? Create(
        int playerId,
        uint sequence,
        Guid actorId,
        UnitActionTarget action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return action.Kind switch
        {
            UnitActionKind.DeployOilExtractor => GameCommand.DeployOilExtractor(
                playerId,
                sequence,
                actorId,
                action.TargetEntityId),
            UnitActionKind.AssignTankerTarget => GameCommand.AssignTankerTarget(
                playerId,
                sequence,
                actorId,
                action.TargetEntityId),
            UnitActionKind.Attack => action.GroundPosition is FixedVector2 groundPosition
                ? GameCommand.AttackGround(playerId, sequence, actorId, groundPosition)
                : GameCommand.Attack(playerId, sequence, actorId, action.TargetEntityId),
            UnitActionKind.RepairBuilding => GameCommand.RepairBuilding(
                playerId,
                sequence,
                actorId,
                action.TargetEntityId),
            UnitActionKind.RepairVehicle => GameCommand.RepairVehicle(
                playerId,
                sequence,
                actorId,
                action.TargetEntityId),
            UnitActionKind.RepairUnit => GameCommand.RepairUnit(
                playerId,
                sequence,
                actorId,
                action.TargetEntityId),
            UnitActionKind.EnterTransport => GameCommand.EnterTransport(
                playerId,
                sequence,
                actorId,
                action.TargetEntityId),
            _ => null,
        };
    }
}
