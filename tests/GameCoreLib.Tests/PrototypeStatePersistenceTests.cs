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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that the runtime state of modular vehicles survives storage and stays in step.
/// </summary>
public sealed class PrototypeStatePersistenceTests
{
    /// <summary>The module-table index of the small Remnants transport assembly.</summary>
    private const int TransportWeaponIndex = 0;

    /// <summary>The module-table index of the Remnants repair assembly.</summary>
    private const int RepairWeaponIndex = 6;

    /// <summary>The module-table index of the Remnants jammer assembly.</summary>
    private const int JammerWeaponIndex = 21;

    /// <summary>The module-table index of the Ashborn berserker assembly.</summary>
    private const int BerserkerWeaponIndex = 25;

    /// <summary>The module-table index of the Mechanoids shield assembly.</summary>
    private const int ShieldWeaponIndex = 26;

    /// <summary>The Remnants machine gunner.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>
    /// Verifies that a loaded transporter survives the level archive unchanged.
    /// </summary>
    [Fact]
    public void LoadedTransporterSurvivesTheLevelArchive()
    {
        var level = new GameLevel(new GameMap(20, 20));
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.None, colorIndex: 0));
        level.AddPlayer(new GamePlayer(1, GameSpriteFaction.Remnants, colorIndex: 1));
        MobileEntity transporter = AddPrototype(level.Map, TransportWeaponIndex, 5, 5, 1);
        MobileEntity passenger = AddInfantry(level.Map, 6, 5, 2);
        passenger.SetContainerEntityId(transporter.Id);

        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, 1);
        GameLevel restored = GameLevelArchiveData.CreateGameLevel(document, 1);
        MobileEntity restoredTransporter = restored.Map.Entities
            .OfType<MobileEntity>()
            .Single(unit => unit.Id == transporter.Id);
        MobileEntity restoredPassenger = restored.Map.Entities
            .OfType<MobileEntity>()
            .Single(unit => unit.Id == passenger.Id);

        Assert.True(restoredPassenger.IsLoaded);
        Assert.Equal(transporter.Id, restoredPassenger.ContainerEntityId);
        Assert.Equal(
            restoredPassenger.Id,
            Assert.Single(TransportSystem.GetPassengers(restored.Map, restoredTransporter)).Id);
        Assert.Equal(4, TransportSystem.GetFreeCapacity(restored.Map, restoredTransporter));
    }

    /// <summary>
    /// Verifies that a stored state overloading a transporter is refused rather than repaired.
    /// </summary>
    [Fact]
    public void OverloadedTransporterIsRejected()
    {
        var map = new GameMap(20, 20);
        MobileEntity transporter = AddPrototype(map, TransportWeaponIndex, 5, 5, 1);
        for (int index = 0; index < 6; index++)
        {
            AddInfantry(map, 6, 5, index + 2).SetContainerEntityId(transporter.Id);
        }

        GameEntity[] entities = [.. map.Entities];
        InvalidDataException error = Assert.Throws<InvalidDataException>(() =>
            GameLevelArchiveData.ValidateEntityTargets(
                entities,
                entities.Select(entity => entity.Id).ToHashSet()));

        Assert.Contains("more than it has room for", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that a state whose passenger points at a foreign carrier is refused.
    /// </summary>
    [Fact]
    public void PassengerOfAnotherPlayerIsRejected()
    {
        var map = new GameMap(20, 20);
        MobileEntity transporter = AddPrototype(map, TransportWeaponIndex, 5, 5, 1);
        MobileEntity passenger = AddInfantry(map, 6, 5, 2, ownerId: 2);
        passenger.SetContainerEntityId(transporter.Id);

        GameEntity[] entities = [.. map.Entities];
        Assert.Throws<InvalidDataException>(() =>
            GameLevelArchiveData.ValidateEntityTargets(
                entities,
                entities.Select(entity => entity.Id).ToHashSet()));
    }

    /// <summary>
    /// Verifies that the aura, repair and transport roles stay in step over a long match.
    /// </summary>
    /// <remarks>
    /// The auras are derived state and deliberately absent from the snapshot, the repair rate is
    /// whole hit points per tick, and a passenger keeps its entry on the map. All three claims
    /// only hold if two peers running the same commands agree tick after tick.
    /// </remarks>
    [Fact]
    public void PrototypeRolesStayDeterministicOverALongMatch()
    {
        LockstepGameState first = CreateMatch();
        LockstepGameState second = CreateMatch();
        Assert.Equal(GameStateHasher.Compute(first), GameStateHasher.Compute(second));

        for (int tick = 1; tick <= 1000; tick++)
        {
            IReadOnlyList<GameCommand> commands = CreateCommands(tick);
            first.ApplyTick(tick, commands);
            second.ApplyTick(tick, commands);
            if (tick % 100 == 0)
            {
                Assert.Equal(GameStateHasher.Compute(first), GameStateHasher.Compute(second));
            }
        }

        // The roles have to have done something, otherwise the run proves nothing.
        MobileEntity transporter = GetUnit(first, TransporterId);
        Assert.Single(TransportSystem.GetPassengers(first.Map, transporter));
        Assert.Equal(
            GetUnit(first, PatientId).MaximumHitPoints,
            GetUnit(first, PatientId).HitPoints);
        Assert.Equal(
            PrototypeAuraSystem.ShieldBonus,
            GetUnit(first, PatientId).TemporaryArmorBonus);
    }

    /// <summary>The identifier of the transport prototype in the deterministic match.</summary>
    private static Guid TransporterId => CreateId(1);

    /// <summary>The identifier of the boarding passenger in the deterministic match.</summary>
    private static Guid PassengerId => CreateId(2);

    /// <summary>The identifier of the repair prototype in the deterministic match.</summary>
    private static Guid RepairerId => CreateId(3);

    /// <summary>The identifier of the repaired unit in the deterministic match.</summary>
    private static Guid PatientId => CreateId(4);

    /// <summary>
    /// Gets the commands both peers apply in one tick.
    /// </summary>
    /// <param name="tick">The tick being applied.</param>
    /// <returns>The command list, empty for every tick without an order.</returns>
    private static IReadOnlyList<GameCommand> CreateCommands(int tick) => tick switch
    {
        1 => [GameCommand.EnterTransport(1, 1, PassengerId, TransporterId)],
        2 => [GameCommand.RepairUnit(1, 2, RepairerId, PatientId)],
        _ => [],
    };

    /// <summary>
    /// Creates the identical starting state both peers run.
    /// </summary>
    /// <returns>The prepared lockstep state.</returns>
    private static LockstepGameState CreateMatch()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        state.AttachGameplayMap(new GameMap(30, 30));

        AddPrototype(state.Map, TransportWeaponIndex, 5, 5, 1);
        AddInfantry(state.Map, 6, 5, 2);
        AddPrototype(state.Map, RepairWeaponIndex, 10, 10, 3);

        // The patient stands next to the repairer, inside the shield and the berserker aura.
        MobileEntity patient = AddPrototype(state.Map, JammerWeaponIndex, 11, 10, 4);
        patient.ApplyDamage(200);
        AddPrototype(state.Map, ShieldWeaponIndex, 12, 10, 5);
        AddPrototype(state.Map, BerserkerWeaponIndex, 10, 11, 6);
        return state;
    }

    /// <summary>Gets one unit of a state by identifier.</summary>
    /// <param name="state">The state to search.</param>
    /// <param name="id">The entity identifier.</param>
    /// <returns>The matching unit.</returns>
    private static MobileEntity GetUnit(LockstepGameState state, Guid id) =>
        state.Map.Entities.OfType<MobileEntity>().Single(unit => unit.Id == id);

    /// <summary>Adds one modular vehicle at a tile position.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="weaponIndex">The module-table index of the upper assembly.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <param name="idSeed">The deterministic identifier seed.</param>
    /// <returns>The added vehicle.</returns>
    private static MobileEntity AddPrototype(
        GameMap map,
        int weaponIndex,
        int tileX,
        int tileY,
        int idSeed)
    {
        int factionColumn = weaponIndex % PrototypeModuleCatalog.FactionVariantCount;
        int definitionId = PrototypeChassisResolver.AllDefinitionIds.Single(candidate =>
            PrototypeChassisResolver.GetChassisSize(candidate) == PrototypeChassisSize.Small &&
            PrototypeChassisResolver.GetFactionColumn(candidate) == factionColumn);
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Small, weaponIndex);
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            TilePosition(tileX, tileY),
            ownerId: 1,
            CreateId(idSeed),
            armorUpgradeLevel: 0,
            configuration.ToConfigurationWord());
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Adds one machine gunner at a tile position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <param name="idSeed">The deterministic identifier seed.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The added unit.</returns>
    private static MobileEntity AddInfantry(
        GameMap map,
        int tileX,
        int tileY,
        int idSeed,
        int ownerId = 1)
    {
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(GunnerDefinitionId),
            TilePosition(tileX, tileY),
            ownerId,
            CreateId(idSeed),
            armorUpgradeLevel: 0);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Creates a reproducible entity identifier.</summary>
    /// <param name="seed">The small positive seed.</param>
    /// <returns>The identifier.</returns>
    private static Guid CreateId(int seed) =>
        new($"00000000-0000-0000-0000-0000000000{seed:D2}");

    /// <summary>Gets the centre of one map tile in world pixels.</summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The world position of the tile centre.</returns>
    private static FixedVector2 TilePosition(int tileX, int tileY) =>
        new(
            Fixed64.FromInt32(tileX * MapTile.WidthInPixels + (MapTile.WidthInPixels / 2)),
            Fixed64.FromInt32(tileY * MapTile.HeightInPixels + (MapTile.HeightInPixels / 2)));
}
