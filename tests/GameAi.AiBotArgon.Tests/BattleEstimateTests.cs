/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Perception;
using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the damage rates and the comparison of two forces that the battle estimate relies on (B8).</summary>
public sealed class BattleEstimateTests
{
    /// <summary>The Remnants machine gunner, strong against infantry.</summary>
    private const int MachineGunnerDefinitionId = 6;

    /// <summary>The Remnants grenadier, strong against vehicles.</summary>
    private const int GrenadierDefinitionId = 9;

    /// <summary>The Remnants Viper Tank.</summary>
    private const int ViperDefinitionId = 54;

    /// <summary>The Remnants Behemoth, which fires two channels together and outranges the guard cannon.</summary>
    private const int BehemothDefinitionId = 57;

    /// <summary>The Remnants guard cannon, a tower with a very short reload.</summary>
    private const int GuardCannonDefinitionId = 103;

    /// <summary>The Ashborn worm tower.</summary>
    private const int WormDefinitionId = 107;

    /// <summary>The Guard Droid bunker reward, armored by 20 %.</summary>
    private const int GuardDroidDefinitionId = 150;

    /// <summary>The Remnants rocket infantry, which hits aircraft.</summary>
    private const int RocketLauncherDefinitionId = 15;

    /// <summary>The Ashborn Wasp Bomber, an aircraft that only rocket infantry and towers hit.</summary>
    private const int WaspBomberDefinitionId = 128;

    /// <summary>The Remnants tanker, an unarmed vehicle that serves as the target.</summary>
    private const int TankerDefinitionId = 48;

    /// <summary>The hit points of a target that outlasts the measurement.</summary>
    private const int TargetHitPoints = 50_000_000;

    /// <summary>The ticks over which the damage is measured: one minute.</summary>
    private const int MeasuredTicks = 1200;

    /// <summary>
    /// The rate follows the engine's firing cycle: one shooter firing at a vehicle for a minute deals within 25 % of
    /// ten seconds' rate per ten seconds. Reload and fire delay alone (<see cref="CombatPower.DamageRate"/>) rate the
    /// guard cannon at 7.7 times its damage.
    /// The machine gunner deals about a fifth more than its rate; its hits depend on the entity identifiers.
    /// </summary>
    [Theory]
    [InlineData(MachineGunnerDefinitionId)]
    [InlineData(GrenadierDefinitionId)]
    [InlineData(BehemothDefinitionId)]
    [InlineData(GuardCannonDefinitionId)]
    [InlineData(WormDefinitionId)]
    [InlineData(GuardDroidDefinitionId)]
    public void DamageRateFollowsTheFiringCycleOfTheEngine(int definitionId)
    {
        CombatDefinition combat = CombatDefinitionCatalog.Get(definitionId);
        int measured = MeasureDamagePerTenSeconds(definitionId);
        int estimated = CombatPower.FiringRate(combat, DamageClass.Vehicle, isAirborneTarget: false);

        Assert.InRange(estimated, measured * 75 / 100, measured * 125 / 100);
    }

    /// <summary>Two equal forces are equally strong, and twice the number is twice the strength (square law).</summary>
    [Fact]
    public void EqualForcesBalanceAndTwiceTheNumberIsTwiceTheStrength()
    {
        BattleBalance equal = CombatForce.Compare(Force((ViperDefinitionId, 10)), Force((ViperDefinitionId, 10)));
        BattleBalance twice = CombatForce.Compare(Force((ViperDefinitionId, 20)), Force((ViperDefinitionId, 10)));

        Assert.Equal(equal.Own, equal.Enemy);
        Assert.InRange((double)twice.Own / twice.Enemy, 1.99, 2.01);
    }

    /// <summary>Machine gunners count against infantry and hardly against vehicles; grenadiers the other way round.</summary>
    [Fact]
    public void EveryWeaponCountsAgainstTheClassOfItsTargets()
    {
        BattleBalance gunnersAgainstInfantry =
            CombatForce.Compare(Force((MachineGunnerDefinitionId, 10)), Force((GrenadierDefinitionId, 10)));
        BattleBalance gunnersAgainstTanks =
            CombatForce.Compare(Force((MachineGunnerDefinitionId, 10)), Force((ViperDefinitionId, 2)));
        BattleBalance grenadiersAgainstTanks =
            CombatForce.Compare(Force((GrenadierDefinitionId, 10)), Force((ViperDefinitionId, 2)));

        Assert.True(gunnersAgainstInfantry.Own > gunnersAgainstTanks.Own * 2,
            $"Against infantry {gunnersAgainstInfantry.Own}, against tanks {gunnersAgainstTanks.Own}.");
        Assert.True(grenadiersAgainstTanks.Own > gunnersAgainstTanks.Own * 3,
            $"Grenadiers {grenadiersAgainstTanks.Own}, gunners {gunnersAgainstTanks.Own}.");
    }

    /// <summary>The armor of the enemy lowers the own strength by the damage it absorbs.</summary>
    [Fact]
    public void ArmorOfTheEnemyLowersTheOwnStrength()
    {
        var plain = new CombatForce();
        plain.Add(CombatDefinitionCatalog.Get(ViperDefinitionId), 2000, armorPercent: 0, isAirborne: false,
            isStructure: false);
        var armored = new CombatForce();
        armored.Add(CombatDefinitionCatalog.Get(ViperDefinitionId), 2000, armorPercent: 36, isAirborne: false,
            isStructure: false);

        BattleBalance against = CombatForce.Compare(Force((ViperDefinitionId, 1)), plain);
        BattleBalance againstArmor = CombatForce.Compare(Force((ViperDefinitionId, 1)), armored);

        Assert.InRange((double)againstArmor.Own / against.Own, 0.79, 0.81);
        Assert.Equal(against.Enemy, againstArmor.Enemy);
    }

    /// <summary>A tower does not reach a unit that outranges it, while the unit still fires at the tower.</summary>
    [Fact]
    public void TowerDoesNotReachAUnitThatOutrangesIt()
    {
        var tower = new CombatForce();
        tower.Add(CombatDefinitionCatalog.Get(GuardCannonDefinitionId), 1000, armorPercent: 0, isAirborne: false,
            isStructure: true);

        BattleBalance outranged = CombatForce.Compare(Force((BehemothDefinitionId, 1)), tower);
        BattleBalance reached = CombatForce.Compare(Force((ViperDefinitionId, 1)), tower);

        Assert.Equal(0, outranged.Enemy);
        Assert.True(outranged.Own > 0);
        Assert.True(reached.Enemy > 0);
    }

    /// <summary>
    /// An area weapon counts for every target one impact reaches: grenadiers are stronger against ten machine gunners
    /// than against one, by the square root of about two targets per impact, while the gunners' own weapon is not.
    /// </summary>
    [Fact]
    public void AreaWeaponsCountForEveryTargetTheyReach()
    {
        BattleBalance grenadiersAgainstTen =
            CombatForce.Compare(Force((GrenadierDefinitionId, 4)), Force((MachineGunnerDefinitionId, 10)));
        BattleBalance grenadiersAgainstOne =
            CombatForce.Compare(Force((GrenadierDefinitionId, 4)), Force((MachineGunnerDefinitionId, 1)));
        BattleBalance gunnersAgainstTen =
            CombatForce.Compare(Force((MachineGunnerDefinitionId, 4)), Force((MachineGunnerDefinitionId, 10)));
        BattleBalance gunnersAgainstOne =
            CombatForce.Compare(Force((MachineGunnerDefinitionId, 4)), Force((MachineGunnerDefinitionId, 1)));

        Assert.InRange((double)grenadiersAgainstTen.Own / grenadiersAgainstOne.Own, 1.3, 1.5);
        Assert.Equal(gunnersAgainstOne.Own, gunnersAgainstTen.Own);
    }

    /// <summary>Aircraft that a force cannot hit take no part in its fight: a ground squad does not count them.</summary>
    [Fact]
    public void AircraftTheForceCannotHitTakeNoPart()
    {
        var bombers = new CombatForce();
        bombers.Add(CombatDefinitionCatalog.Get(WaspBomberDefinitionId), 1500, armorPercent: 0, isAirborne: true,
            isStructure: false);
        CombatForce tanks = Force((ViperDefinitionId, 4));
        CombatForce rockets = Force((RocketLauncherDefinitionId, 4));

        BattleBalance groundOnly = CombatForce.Compare(tanks, bombers);
        BattleBalance withAirDefense = CombatForce.Compare(rockets, bombers);

        Assert.Equal(0, groundOnly.Enemy);
        Assert.Equal(CombatForce.Compare(tanks, new CombatForce()).Own, groundOnly.Own);
        Assert.True(withAirDefense.Enemy > 0);
    }

    /// <summary>Against no known enemy a force keeps its strength against vehicles, and an empty force has none.</summary>
    [Fact]
    public void ForceWithoutAnEnemyKeepsItsStrengthAgainstVehicles()
    {
        BattleBalance alone = CombatForce.Compare(Force((ViperDefinitionId, 4)), new CombatForce());
        BattleBalance tanks = CombatForce.Compare(Force((ViperDefinitionId, 4)), Force((ViperDefinitionId, 1)));

        Assert.Equal(tanks.Own, alone.Own);
        Assert.Equal(0, alone.Enemy);
    }

    /// <summary>Creates a force of fighters at full hit points without armor.</summary>
    private static CombatForce Force(params (int DefinitionId, int Count)[] fighters)
    {
        var force = new CombatForce();
        foreach ((int definitionId, int count) in fighters)
        {
            for (int index = 0; index < count; index++)
            {
                force.Add(CombatDefinitionCatalog.Get(definitionId),
                    UnitDefinitionCatalog.Get(definitionId).MaximumHitPoints, armorPercent: 0, isAirborne: false,
                    isStructure: false);
            }
        }

        return force;
    }

    /// <summary>Lets one shooter fire at an unarmed tanker in range and measures its damage per ten seconds.</summary>
    private static int MeasureDamagePerTenSeconds(int definitionId)
    {
        var level = new GameLevel(new GameMap(128, 128));
        level.AddStartPosition(new StartPosition { PosX = 10 * MapTile.WidthInPixels, PosY = 10 * MapTile.HeightInPixels });
        level.AddStartPosition(new StartPosition { PosX = 118 * MapTile.WidthInPixels, PosY = 118 * MapTile.HeightInPixels });
        HeadlessMatch match = HeadlessMatch.Create(new HeadlessMatchSetup(level, [
            new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, teamId: 1),
            new HeadlessPlayerSetup(2, GameSpriteFaction.Mechanoids, teamId: 2)])
        {
            StartingForce = HeadlessStartingForce.DeployedBase,
            RandomSeed = 4711,
        });

        CombatDefinition combat = CombatDefinitionCatalog.Get(definitionId);
        int distance = Math.Max(combat.MinimumRangeInPixels / MapTile.WidthInPixels + 2,
            combat.MaximumRangeInPixels / MapTile.WidthInPixels - 2);
        DamageableEntity shooter = CreateShooter(definitionId, Tile(60, 64));
        var target = new Vehicle(Tile(60 + distance, 64), TargetHitPoints, 2, TankerDefinitionId,
            UnitDefinitionCatalog.Get(TankerDefinitionId).SpriteId);
        shooter.RestorePersistentState(new Guid(1, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]));
        target.RestorePersistentState(new Guid(2, 0, 0, [0, 0, 0, 0, 0, 0, 0, 2]));
        match.State.Map.AddEntity(shooter);
        match.State.Map.AddEntity(target);

        for (int tick = 0; tick < 3000 && target.HitPoints == TargetHitPoints; tick++)
        {
            Order(shooter, target, tick);
            match.AdvanceTick();
        }

        int start = target.HitPoints;
        for (int tick = 0; tick < MeasuredTicks; tick++)
        {
            Order(shooter, target, tick);
            match.AdvanceTick();
        }

        return (start - target.HitPoints) * 200 / MeasuredTicks;
    }

    /// <summary>Repeats the attack order of a mobile shooter; a tower acquires the target by itself.</summary>
    private static void Order(DamageableEntity shooter, GameEntity target, int tick)
    {
        if (shooter is MobileEntity mobile && tick % 20 == 0)
        {
            mobile.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        }
    }

    /// <summary>Creates a shooter of player 1 that outlasts the measurement.</summary>
    private static DamageableEntity CreateShooter(int definitionId, FixedVector2 position)
    {
        if (BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? building))
        {
            return new Tower(position, TargetHitPoints, 1, definitionId, building.SpriteId,
                (TowerKind)(definitionId - GuardCannonDefinitionId))
            {
                State = StructureState.Operational,
            };
        }

        UnitDefinition unit = UnitDefinitionCatalog.Get(definitionId);
        return ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product) &&
            product.Kind == ProductionProductKind.Infantry
                ? new Infantry(position, TargetHitPoints, 1, definitionId, unit.SpriteId)
                : new Vehicle(position, TargetHitPoints, 1, definitionId, unit.SpriteId);
    }

    /// <summary>Gets the centre of a tile.</summary>
    private static FixedVector2 Tile(int x, int y) =>
        FixedVector2.FromPixels(x * MapTile.WidthInPixels + MapTile.WidthInPixels / 2,
            y * MapTile.HeightInPixels + MapTile.HeightInPixels / 2);
}
