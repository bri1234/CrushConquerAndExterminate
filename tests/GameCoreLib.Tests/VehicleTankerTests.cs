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

using GameCoreLib.Entity;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies tanker content state and persistence.
/// </summary>
public sealed class VehicleTankerTests
{
    /// <summary>Recognizes only the three faction tanker definitions and enforces their capacity.</summary>
    [Fact]
    public void TankerDefinitionsUseOriginalFourHundredCapacity()
    {
        foreach (int definitionId in new[] { 48, 49, 50 })
        {
            Vehicle tanker = CreateVehicle(definitionId);
            tanker.RestoreTankContent(Vehicle.MaximumTankerContent);

            Assert.True(tanker.IsTanker);
            Assert.Equal(400, tanker.TankContent);
            Assert.Throws<ArgumentOutOfRangeException>(
                () => tanker.RestoreTankContent(401));
        }

        Vehicle ordinaryVehicle = CreateVehicle(51);
        Assert.False(ordinaryVehicle.IsTanker);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ordinaryVehicle.RestoreTankContent(1));
    }

    /// <summary>
    /// Retains tanker content through the current CCE entity document.
    /// </summary>
    [Fact]
    public void TankContentRoundTripsThroughEntityDocument()
    {
        Vehicle source = CreateVehicle(50);
        source.RestoreTankContent(275);

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(source);
        Vehicle restored = Assert.IsType<Vehicle>(GameLevelArchiveData.CreateEntity(document));

        Assert.Equal(275, document.TankContent);
        Assert.Equal(TankerControlMode.Automatic, document.TankerControlMode);
        Assert.Equal(TankerState.Idle, document.TankerState);
        Assert.Equal(275, restored.TankContent);
        Assert.Equal(TankerControlMode.Automatic, restored.TankerControlMode);
        Assert.Equal(TankerState.Idle, restored.TankerState);
        Assert.Equal(source.DefinitionId, restored.DefinitionId);
    }

    /// <summary>
    /// Retains a manually parked tanker through the current CCE entity document.
    /// </summary>
    [Fact]
    public void ManualControlModeRoundTripsThroughEntityDocument()
    {
        Vehicle source = CreateVehicle(48);
        source.ParkTanker();

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(source);
        Vehicle restored = Assert.IsType<Vehicle>(GameLevelArchiveData.CreateEntity(document));

        Assert.Equal(TankerControlMode.ManualPosition, document.TankerControlMode);
        Assert.Equal(TankerControlMode.ManualPosition, restored.TankerControlMode);
        Assert.Equal(TankerState.Parked, restored.TankerState);
    }

    /// <summary>
    /// Retains an explicit route leading out of a serviced structure.
    /// </summary>
    [Fact]
    public void LeavingRouteRoundTripsThroughEntityDocument()
    {
        Vehicle source = CreateVehicle(48);
        source.RestoreTankContent(Vehicle.MaximumTankerContent);
        Guid targetId = Guid.NewGuid();
        FixedVector2 entrance = FixedVector2.FromPixels(32, 48);
        FixedVector2 staging = FixedVector2.FromPixels(16, 64);
        source.AssignTankerDockingRoute(
            TankerState.LeavingOilExtractor,
            targetId,
            [entrance, staging]);

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(source);
        Vehicle restored = Assert.IsType<Vehicle>(GameLevelArchiveData.CreateEntity(document));

        Assert.Equal(TankerState.LeavingOilExtractor, restored.TankerState);
        Assert.Equal(targetId, restored.TankerTargetEntityId);
        Assert.Equal(staging, restored.Destination);
        Assert.Equal([entrance, staging], restored.NavigationPath);
    }

    /// <summary>
    /// Creates one catalog vehicle at the origin.
    /// </summary>
    /// <param name="definitionId">The unit definition identifier.</param>
    /// <returns>The created vehicle.</returns>
    private static Vehicle CreateVehicle(int definitionId)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        return new Vehicle(
            FixedVector2.Zero,
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
    }
}
