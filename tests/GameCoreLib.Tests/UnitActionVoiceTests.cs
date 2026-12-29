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
using GameCoreLib.Audio;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies which spoken response an accepted entity action earns.
/// </summary>
public sealed class UnitActionVoiceTests
{
    private const int MobileDerrickDefinitionId = 45;
    private const int RemnantTankerDefinitionId = 48;

    /// <summary>
    /// Answers only an attack on an object from the object-order pool.
    /// </summary>
    [Fact]
    public void AnAttackOnAnObjectUsesTheObjectOrderPool()
    {
        UnitActionTarget attack = CreateAction(UnitActionKind.Attack);

        Assert.Equal(UnitVoiceKind.OrderedToEntity, UnitActionVoice.GetKind(attack));
    }

    /// <summary>Answers an attack on bare ground like an ordinary order.</summary>
    [Fact]
    public void AnAttackOnBareGroundUsesTheOrdinaryOrderPool()
    {
        UnitActionTarget attack = new(
            UnitActionKind.Attack,
            Guid.Empty,
            [Guid.NewGuid()],
            FixedVector2.FromPixels(100, 100));

        Assert.Equal(UnitVoiceKind.Ordered, UnitActionVoice.GetKind(attack));
    }

    /// <summary>
    /// Answers every other action like an ordinary order even though it names an object.
    /// </summary>
    /// <param name="kind">An action that does not attack.</param>
    [Theory]
    [InlineData(UnitActionKind.DeployOilExtractor)]
    [InlineData(UnitActionKind.AssignTankerTarget)]
    [InlineData(UnitActionKind.RepairBuilding)]
    [InlineData(UnitActionKind.RepairVehicle)]
    [InlineData(UnitActionKind.RepairUnit)]
    [InlineData(UnitActionKind.EnterTransport)]
    public void AnyOtherActionUsesTheOrdinaryOrderPool(UnitActionKind kind)
    {
        UnitActionTarget action = CreateAction(kind);

        Assert.Equal(UnitVoiceKind.Ordered, UnitActionVoice.GetKind(action));
    }

    /// <summary>
    /// Lets a mobile derrick sent onto oil answer instead of drawing from its empty pool.
    /// </summary>
    [Fact]
    public void AMobileDerrickSentOntoOilAnswers()
    {
        Assert.True(UnitVoiceCatalog.TryGet(MobileDerrickDefinitionId, out UnitVoiceProfile? derrick));
        UnitVoiceKind kind = UnitActionVoice.GetKind(
            CreateAction(UnitActionKind.DeployOilExtractor));

        Assert.Equal([19, 20, 21, 22], derrick.GetSounds(kind, veteranRank: 0));
    }

    /// <summary>
    /// Lets a tanker sent to a derrick acknowledge the order rather than answer with an attack line.
    /// </summary>
    [Fact]
    public void ATankerSentToADerrickAcknowledgesTheOrder()
    {
        Assert.True(UnitVoiceCatalog.TryGet(RemnantTankerDefinitionId, out UnitVoiceProfile? tanker));
        UnitVoiceKind kind = UnitActionVoice.GetKind(
            CreateAction(UnitActionKind.AssignTankerTarget));

        Assert.Equal([19, 20, 21, 22], tanker.GetSounds(kind, veteranRank: 0));
    }

    /// <summary>
    /// Creates one action that names a target entity.
    /// </summary>
    /// <param name="kind">The action to create.</param>
    /// <returns>The action with one actor and one target entity.</returns>
    private static UnitActionTarget CreateAction(UnitActionKind kind) =>
        new(kind, Guid.NewGuid(), [Guid.NewGuid()]);
}
