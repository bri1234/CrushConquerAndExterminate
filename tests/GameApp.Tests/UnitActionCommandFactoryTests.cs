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

using GameApp.Networking;
using GameCoreLib.Actions;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies that every orderable unit action reaches the simulation as a command.
/// </summary>
public sealed class UnitActionCommandFactoryTests
{
    /// <summary>
    /// Verifies that no action kind is silently dropped on its way to the simulation.
    /// </summary>
    /// <remarks>
    /// An action the cursor offers but the factory does not know would look like a working
    /// order to the player and do nothing at all, which is how the repair and boarding orders
    /// were lost when they were added.
    /// </remarks>
    [Fact]
    public void EveryActionKindProducesACommand()
    {
        Guid actorId = new("00000000-0000-0000-0000-000000000001");
        Guid targetId = new("00000000-0000-0000-0000-000000000002");
        foreach (UnitActionKind kind in Enum.GetValues<UnitActionKind>())
        {
            var action = new UnitActionTarget(kind, targetId, [actorId]);

            GameCommand? command = UnitActionCommandFactory.Create(1, 1, actorId, action);

            Assert.True(command.HasValue, $"The action {kind} produces no command.");
            GameCommand order = command.Value;
            Assert.Equal(actorId, order.UnitId);
            Assert.Equal(targetId, order.TargetEntityId);
            Assert.Equal(1, order.PlayerId);
        }
    }

    /// <summary>
    /// Verifies that a forced attack on bare ground becomes the ground-attack command.
    /// </summary>
    [Fact]
    public void ForcedGroundAttackBecomesItsOwnCommand()
    {
        Guid actorId = new("00000000-0000-0000-0000-000000000001");
        var action = new UnitActionTarget(
            UnitActionKind.Attack,
            Guid.Empty,
            [actorId],
            FixedVector2.FromPixels(64, 96));

        GameCommand? command = UnitActionCommandFactory.Create(1, 1, actorId, action);

        Assert.True(command.HasValue);
        Assert.Equal(GameCommandKind.Attack, command.Value.Kind);
        Assert.Null(command.Value.TargetEntityId);
    }
}
