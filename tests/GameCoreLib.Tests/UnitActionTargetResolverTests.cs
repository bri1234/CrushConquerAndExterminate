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
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies selected-unit attack, oil-deployment, and repair target resolution.
/// </summary>
public sealed class UnitActionTargetResolverTests
{
    /// <summary>
    /// Resolves every faction's tanker against its matching oil and power structures.
    /// </summary>
    /// <param name="tankerDefinitionId">The faction tanker definition.</param>
    /// <param name="oilExtractorDefinitionId">The matching oil extractor definition.</param>
    /// <param name="powerStationDefinitionId">The matching power-station definition.</param>
    [Theory]
    [InlineData(48, 87, 84)]
    [InlineData(49, 88, 85)]
    [InlineData(50, 89, 86)]
    public void TankerCanTargetCompatibleStructures(
        int tankerDefinitionId,
        int oilExtractorDefinitionId,
        int powerStationDefinitionId)
    {
        MobileEntity tanker = CreateUnit(tankerDefinitionId, ownerId: 1);
        Building oilExtractor = CreateBuilding(ownerId: 1, definitionId: oilExtractorDefinitionId);
        Building powerStation = CreateBuilding(ownerId: 1, definitionId: powerStationDefinitionId);

        UnitActionTarget? oilAction = UnitActionTargetResolver.Resolve([tanker], 1, oilExtractor);
        UnitActionTarget? powerAction = UnitActionTargetResolver.Resolve([tanker], 1, powerStation);

        Assert.Equal(UnitActionKind.AssignTankerTarget, oilAction?.Kind);
        Assert.Equal(UnitActionKind.AssignTankerTarget, powerAction?.Kind);
        Assert.Equal([tanker.Id], oilAction?.ActorIds);
        Assert.Equal([tanker.Id], powerAction?.ActorIds);
    }

    /// <summary>
    /// Rejects foreign and faction-incompatible tanker structures.
    /// </summary>
    [Fact]
    public void TankerTargetRequiresOwnedCompatibleStructure()
    {
        MobileEntity tanker = CreateUnit(definitionId: 48, ownerId: 1);
        Building enemy = CreateBuilding(ownerId: 2, definitionId: 87);
        Building wrongFaction = CreateBuilding(ownerId: 1, definitionId: 88);

        Assert.Null(UnitActionTargetResolver.Resolve([tanker], 1, enemy));
        Assert.Null(UnitActionTargetResolver.Resolve([tanker], 1, wrongFaction));
    }

    /// <summary>
    /// Offers a power station while a tanker is loading inside its drill rig.
    /// </summary>
    [Fact]
    public void LoadingTankerCanTargetPowerStation()
    {
        Vehicle tanker = Assert.IsType<Vehicle>(CreateUnit(definitionId: 48, ownerId: 1));
        Building oilExtractor = CreateBuilding(ownerId: 1, definitionId: 87);
        Building powerStation = CreateBuilding(ownerId: 1, definitionId: 84);
        tanker.AssignTankerDockingRoute(
            TankerState.BackingIntoOilExtractor,
            oilExtractor.Id,
            [FixedVector2.Zero]);
        tanker.BeginTankerLoading();

        UnitActionTarget? action = UnitActionTargetResolver.Resolve(
            [tanker],
            localPlayerId: 1,
            powerStation);

        Assert.Equal(UnitActionKind.AssignTankerTarget, action?.Kind);
        Assert.Equal(powerStation.Id, action?.TargetEntityId);
        Assert.Equal([tanker.Id], action?.ActorIds);
    }

    /// <summary>
    /// Loads combat capability from the attack collection.
    /// </summary>
    [Fact]
    public void UnitDefinitionsIdentifyCombatAndSupportUnits()
    {
        Assert.True(UnitDefinitionCatalog.Get(6).CanAttack);
        Assert.False(UnitDefinitionCatalog.Get(23).CanAttack);
        Assert.True(UnitDefinitionCatalog.Get(23).CanRepair);
        Assert.False(UnitDefinitionCatalog.Get(6).CanRepair);
    }

    /// <summary>
    /// Resolves enemy units and enemy buildings as attack targets.
    /// </summary>
    [Fact]
    public void ArmedUnitCanAttackEnemyUnitAndBuilding()
    {
        MobileEntity attacker = CreateUnit(definitionId: 6, ownerId: 1);
        MobileEntity enemyUnit = CreateUnit(definitionId: 7, ownerId: 2);
        Building enemyBuilding = CreateBuilding(ownerId: 2);

        UnitActionTarget? unitAction = UnitActionTargetResolver.Resolve(
            [attacker],
            localPlayerId: 1,
            enemyUnit);
        UnitActionTarget? buildingAction = UnitActionTargetResolver.Resolve(
            [attacker],
            localPlayerId: 1,
            enemyBuilding);

        Assert.Equal(UnitActionKind.Attack, unitAction?.Kind);
        Assert.Equal(enemyUnit.Id, unitAction?.TargetEntityId);
        Assert.Equal([attacker.Id], unitAction?.ActorIds);
        Assert.Equal(UnitActionKind.Attack, buildingAction?.Kind);
        Assert.Equal(enemyBuilding.Id, buildingAction?.TargetEntityId);
    }

    /// <summary>
    /// Excludes unarmed and foreign selected units from an attack action.
    /// </summary>
    [Fact]
    public void AttackContainsOnlyOwnedArmedSelectedUnits()
    {
        MobileEntity attacker = CreateUnit(definitionId: 6, ownerId: 1);
        MobileEntity technician = CreateUnit(definitionId: 23, ownerId: 1);
        MobileEntity foreignAttacker = CreateUnit(definitionId: 7, ownerId: 2);
        MobileEntity enemy = CreateUnit(definitionId: 8, ownerId: 2);

        UnitActionTarget? action = UnitActionTargetResolver.Resolve(
            [technician, foreignAttacker, attacker],
            localPlayerId: 1,
            enemy);

        Assert.NotNull(action);
        Assert.Equal([attacker.Id], action.ActorIds);
    }

    /// <summary>
    /// Does not attack friendly or destroyed entities.
    /// </summary>
    [Fact]
    public void AttackRequiresLivingEnemyTarget()
    {
        MobileEntity attacker = CreateUnit(definitionId: 6, ownerId: 1);
        MobileEntity friendly = CreateUnit(definitionId: 7, ownerId: 1);
        MobileEntity destroyedEnemy = CreateUnit(definitionId: 8, ownerId: 2);
        destroyedEnemy.ApplyDamage(destroyedEnemy.MaximumHitPoints);

        Assert.Null(UnitActionTargetResolver.Resolve([attacker], 1, friendly));
        Assert.Null(UnitActionTargetResolver.Resolve([attacker], 1, destroyedEnemy));
    }

    /// <summary>
    /// Forces an attack against an owned unit without ordering that unit to attack itself.
    /// </summary>
    [Fact]
    public void ForcedAttackCanTargetOwnedUnitAndExcludesTheTargetActor()
    {
        MobileEntity attacker = CreateUnit(definitionId: 6, ownerId: 1);
        MobileEntity target = CreateUnit(definitionId: 7, ownerId: 1);

        UnitActionTarget? action = UnitActionTargetResolver.ResolveForcedAttack(
            [target, attacker],
            localPlayerId: 1,
            target);

        Assert.Null(UnitActionTargetResolver.Resolve([attacker], 1, target));
        Assert.Equal(UnitActionKind.Attack, action?.Kind);
        Assert.Equal(target.Id, action?.TargetEntityId);
        Assert.Equal([attacker.Id], action?.ActorIds);
    }

    /// <summary>
    /// Allows a forced attack against an allied unit while protecting the ally's building.
    /// </summary>
    [Fact]
    public void ForcedAttackCanTargetAlliedUnitButNotAlliedBuilding()
    {
        MobileEntity attacker = CreateUnit(definitionId: 6, ownerId: 1);
        MobileEntity alliedUnit = CreateUnit(definitionId: 7, ownerId: 2);
        Building alliedBuilding = CreateBuilding(ownerId: 2);
        var match = new MultiplayerMatchState(
            new Dictionary<int, int>
            {
                [1] = 1,
                [2] = 1,
                [3] = 2,
            },
            MultiplayerVictoryMode.DeathMatch);

        UnitActionTarget? unitAction = UnitActionTargetResolver.ResolveForcedAttack(
            [attacker],
            localPlayerId: 1,
            alliedUnit,
            match);

        Assert.Null(UnitActionTargetResolver.Resolve([attacker], 1, alliedUnit, match));
        Assert.Equal(UnitActionKind.Attack, unitAction?.Kind);
        Assert.Null(UnitActionTargetResolver.ResolveForcedAttack(
            [attacker],
            localPlayerId: 1,
            alliedBuilding,
            match));
    }

    /// <summary>
    /// Requires a living target and at least one eligible armed attacker for a forced attack.
    /// </summary>
    [Fact]
    public void ForcedAttackRejectsDestroyedTargetsAndUnarmedSelections()
    {
        MobileEntity attacker = CreateUnit(definitionId: 6, ownerId: 1);
        MobileEntity technician = CreateUnit(definitionId: 23, ownerId: 1);
        MobileEntity livingTarget = CreateUnit(definitionId: 7, ownerId: 1);
        MobileEntity destroyedTarget = CreateUnit(definitionId: 8, ownerId: 1);
        destroyedTarget.ApplyDamage(destroyedTarget.MaximumHitPoints);

        Assert.Null(UnitActionTargetResolver.ResolveForcedAttack([technician], 1, livingTarget));
        Assert.Null(UnitActionTargetResolver.ResolveForcedAttack([attacker], 1, destroyedTarget));
    }

    /// <summary>
    /// Resolves every faction's mobile oil extractor for an oil patch.
    /// </summary>
    /// <param name="definitionId">The mobile oil-extractor definition.</param>
    [Theory]
    [InlineData(45)]
    [InlineData(46)]
    [InlineData(47)]
    public void MobileOilExtractorCanTargetOilPatch(int definitionId)
    {
        MobileEntity oilExtractor = CreateUnit(definitionId, ownerId: 1);
        var oilPatch = new OilPatch(FixedVector2.Zero, ownerId: 0, spriteId: 16);

        UnitActionTarget? action = UnitActionTargetResolver.Resolve(
            [oilExtractor],
            localPlayerId: 1,
            oilPatch);

        Assert.Equal(UnitActionKind.DeployOilExtractor, action?.Kind);
        Assert.Equal([oilExtractor.Id], action?.ActorIds);
    }

    /// <summary>
    /// Does not treat another deployable or ordinary vehicle as an oil extractor.
    /// </summary>
    [Fact]
    public void OilPatchRequiresMobileOilExtractor()
    {
        MobileEntity mobileOutpost = CreateUnit(definitionId: 42, ownerId: 1);
        MobileEntity armedVehicle = CreateUnit(definitionId: 54, ownerId: 1);
        var oilPatch = new OilPatch(FixedVector2.Zero, ownerId: 0, spriteId: 16);

        Assert.Null(UnitActionTargetResolver.Resolve([mobileOutpost], 1, oilPatch));
        Assert.Null(UnitActionTargetResolver.Resolve([armedVehicle], 1, oilPatch));
    }

    /// <summary>
    /// Does not offer an occupied and hidden oil source as a deployment target.
    /// </summary>
    [Fact]
    public void OccupiedOilPatchCannotBeTargeted()
    {
        MobileEntity oilExtractor = CreateUnit(definitionId: 45, ownerId: 1);
        var oilPatch = new OilPatch(FixedVector2.Zero, ownerId: 0, spriteId: 16);
        oilPatch.Occupy(new Guid("00000000-0000-0000-0000-000000000087"));

        Assert.Null(UnitActionTargetResolver.Resolve([oilExtractor], 1, oilPatch));
    }

    /// <summary>
    /// Resolves a damaged vehicle and an owned repair bay as a repair-bay order.
    /// </summary>
    /// <param name="definitionId">The faction-specific repair bay definition.</param>
    [Theory]
    [InlineData(96)]
    [InlineData(97)]
    [InlineData(98)]
    public void DamagedVehicleCanTargetOwnedRepairBay(int definitionId)
    {
        MobileEntity vehicle = CreateUnit(54, ownerId: 1);
        Building repairBay = CreateBuilding(ownerId: 1, definitionId);
        vehicle.ApplyDamage(100);

        UnitActionTarget? action = UnitActionTargetResolver.Resolve(
            [vehicle],
            localPlayerId: 1,
            repairBay);

        Assert.Equal(UnitActionKind.RepairVehicle, action?.Kind);
        Assert.Equal(repairBay.Id, action?.TargetEntityId);
    }

    /// <summary>
    /// Offers no repair-bay order for a vehicle that has taken no damage.
    /// </summary>
    [Fact]
    public void UndamagedVehicleCannotTargetRepairBay()
    {
        MobileEntity vehicle = CreateUnit(54, ownerId: 1);
        Building repairBay = CreateBuilding(ownerId: 1, definitionId: 96);

        Assert.Null(UnitActionTargetResolver.Resolve([vehicle], localPlayerId: 1, repairBay));
    }

    /// <summary>
    /// Resolves the Technician, Tinkerer, and Repair Drone as repair actors.
    /// </summary>
    /// <param name="definitionId">The repair-unit definition.</param>
    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    public void RepairUnitCanTargetOwnedDamagedBuilding(int definitionId)
    {
        MobileEntity repairUnit = CreateUnit(definitionId, ownerId: 1);
        Building building = CreateBuilding(ownerId: 1);
        building.ApplyDamage(100);

        UnitActionTarget? action = UnitActionTargetResolver.Resolve(
            [repairUnit],
            localPlayerId: 1,
            building);

        Assert.Equal(UnitActionKind.RepairBuilding, action?.Kind);
        Assert.Equal([repairUnit.Id], action?.ActorIds);
    }

    /// <summary>
    /// Requires an owned, damaged, operational building for repair.
    /// </summary>
    [Fact]
    public void RepairRejectsHealthyAndEnemyBuildings()
    {
        MobileEntity repairUnit = CreateUnit(definitionId: 23, ownerId: 1);
        Building healthy = CreateBuilding(ownerId: 1);
        Building enemy = CreateBuilding(ownerId: 2);
        enemy.ApplyDamage(100);

        Assert.Null(UnitActionTargetResolver.Resolve([repairUnit], 1, healthy));
        Assert.Null(UnitActionTargetResolver.Resolve([repairUnit], 1, enemy));
    }

    /// <summary>
    /// Creates a producible unit with its catalog definition.
    /// </summary>
    /// <param name="definitionId">The unit-definition identifier.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The created mobile entity.</returns>
    private static MobileEntity CreateUnit(int definitionId, int ownerId)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        return definition.Kind switch
        {
            ProductionProductKind.Infantry => new Infantry(
                FixedVector2.Zero,
                definition.MaximumHitPoints,
                ownerId,
                definition.DefinitionId,
                definition.SpriteId),
            ProductionProductKind.Vehicle => new Vehicle(
                FixedVector2.Zero,
                definition.MaximumHitPoints,
                ownerId,
                definition.DefinitionId,
                definition.SpriteId),
            ProductionProductKind.Aircraft => new Aircraft(
                FixedVector2.Zero,
                definition.MaximumHitPoints,
                ownerId,
                definition.DefinitionId,
                definition.SpriteId),
            _ => throw new InvalidOperationException("The definition is not a mobile unit."),
        };
    }

    /// <summary>
    /// Creates a regular operational building.
    /// </summary>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The created building.</returns>
    private static Building CreateBuilding(int ownerId, int definitionId = 75)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        return new Building(
            FixedVector2.Zero,
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
    }
}
