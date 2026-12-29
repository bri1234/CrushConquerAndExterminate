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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the attack check, the armour formula, and the cliff visibility table.
/// </summary>
public sealed class AttackEvaluatorTests
{
    /// <summary>The Remnants machine gunner: 176 pixels of range, no dead zone.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants grenadier: 224 pixels of range behind a 96 pixel dead zone.</summary>
    private const int GrenadierDefinitionId = 9;

    /// <summary>
    /// Distinguishes the four ways an attack can fail from the one way it succeeds.
    /// </summary>
    [Fact]
    public void EveryReadinessReasonIsReachable()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        CombatDefinition definition = CombatDefinitionCatalog.Get(GunnerDefinitionId);
        WeaponDefinition weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 320, pixelY: 320);

        Infantry near = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 420, pixelY: 320);
        Infantry far = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 900, pixelY: 320);
        var evaluator = new AttackEvaluator(new LineOfSight(map));

        Assert.Equal(AttackReadiness.Ready, evaluator.Evaluate(attacker, definition, weapon, near));
        Assert.Equal(AttackReadiness.TooFar, evaluator.Evaluate(attacker, definition, weapon, far));

        near.ApplyDamage(near.MaximumHitPoints);
        Assert.Equal(
            AttackReadiness.InvalidTarget,
            evaluator.Evaluate(attacker, definition, weapon, near));
    }

    /// <summary>
    /// Keeps ordinary evaluation friendly-safe while allowing an explicitly ordered attack.
    /// </summary>
    [Fact]
    public void OrderedAttackCanEvaluateFriendlyTarget()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        CombatDefinition definition = CombatDefinitionCatalog.Get(GunnerDefinitionId);
        WeaponDefinition weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 320, pixelY: 320);
        Infantry friendly = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 420, pixelY: 320);
        var evaluator = new AttackEvaluator(new LineOfSight(map));

        Assert.Equal(
            AttackReadiness.InvalidTarget,
            evaluator.Evaluate(attacker, definition, weapon, friendly));
        Assert.Equal(
            AttackReadiness.Ready,
            evaluator.EvaluateOrderedAttack(
                attacker,
                definition,
                weapon,
                AttackTarget.FromEntity(friendly)));
    }

    /// <summary>
    /// Refuses a target inside the dead zone of a weapon with a minimum range.
    /// </summary>
    [Fact]
    public void ATargetInsideTheDeadZoneIsTooClose()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        CombatDefinition definition = CombatDefinitionCatalog.Get(GrenadierDefinitionId);
        WeaponDefinition weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        Infantry attacker = AddUnit(map, GrenadierDefinitionId, ownerId: 1, pixelX: 320, pixelY: 320);
        var evaluator = new AttackEvaluator(new LineOfSight(map));

        Assert.True(definition.MinimumRangeInPixels > 0);
        Infantry inside = AddUnit(
            map,
            GunnerDefinitionId,
            ownerId: 2,
            pixelX: 320 + (definition.MinimumRangeInPixels / 2),
            pixelY: 320);
        Infantry outside = AddUnit(
            map,
            GunnerDefinitionId,
            ownerId: 2,
            pixelX: 320 + definition.MinimumRangeInPixels + 16,
            pixelY: 320);

        Assert.Equal(AttackReadiness.TooClose, evaluator.Evaluate(attacker, definition, weapon, inside));
        Assert.Equal(AttackReadiness.Ready, evaluator.Evaluate(attacker, definition, weapon, outside));
    }

    /// <summary>
    /// Reports a blocked line of sight rather than a range problem.
    /// </summary>
    [Fact]
    public void BlockedTerrainReportsABlockedLine()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        CombatDefinition definition = CombatDefinitionCatalog.Get(GunnerDefinitionId);
        WeaponDefinition weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 176, pixelY: 176);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 304, pixelY: 176);
        map.Tiles[7, 5].Terrain = TerrainAttribute.Impassable;

        var evaluator = new AttackEvaluator(new LineOfSight(map));

        Assert.Equal(
            AttackReadiness.BlockedLineOfSight,
            evaluator.Evaluate(attacker, definition, weapon, victim));
    }

    /// <summary>
    /// Refuses an airborne target unless the weapon is allowed to engage one.
    /// </summary>
    [Fact]
    public void GroundWeaponsCannotEngageAircraft()
    {
        var map = new GameMap(60, 60);
        map.AssignRandomSeed(1);
        CombatDefinition definition = CombatDefinitionCatalog.Get(GunnerDefinitionId);
        WeaponDefinition weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 320, pixelY: 320);

        var aircraft = new Aircraft(
            FixedVector2.FromPixels(400, 320),
            maximumHitPoints: 1000,
            ownerId: 2,
            definitionId: 124,
            spriteId: 180);
        map.AddEntity(aircraft);
        var evaluator = new AttackEvaluator(new LineOfSight(map));

        Assert.False(weapon.Flags.HasFlag(WeaponFlags.CanTargetAir));
        Assert.Equal(AttackReadiness.Ready, evaluator.Evaluate(attacker, definition, weapon, aircraft));

        aircraft.EnterFlightState(AircraftFlightState.Flying);

        Assert.Equal(
            AttackReadiness.WrongDomain,
            evaluator.Evaluate(attacker, definition, weapon, aircraft));
    }

    /// <summary>
    /// Reduces damage by the target's armour without ever going negative.
    /// </summary>
    [Fact]
    public void ArmourReducesDamageProportionally()
    {
        Assert.Equal(100, DamageResolver.GetEffectiveDamage(100, 0));
        Assert.Equal(70, DamageResolver.GetEffectiveDamage(100, 30));
        Assert.Equal(0, DamageResolver.GetEffectiveDamage(100, 100));
        Assert.Equal(0, DamageResolver.GetEffectiveDamage(0, 30));

        // Integer division rounds the reduction down, which favours the attacker on small hits.
        Assert.Equal(1, DamageResolver.GetEffectiveDamage(1, 30));
        Assert.Throws<ArgumentOutOfRangeException>(() => DamageResolver.GetEffectiveDamage(-1, 0));
    }

    /// <summary>
    /// Lets a cliff cover exactly three of the eight shooting directions.
    /// </summary>
    [Fact]
    public void EveryCliffPassesExactlyThreeDirections()
    {
        TerrainAttribute[] cliffs =
        [
            TerrainAttribute.CliffSouth,
            TerrainAttribute.CliffNorth,
            TerrainAttribute.CliffWest,
            TerrainAttribute.CliffEast,
            TerrainAttribute.CliffNorthWest,
            TerrainAttribute.CliffNorthEast,
            TerrainAttribute.CliffSouthWest,
            TerrainAttribute.CliffSouthEast,
        ];

        foreach (TerrainAttribute cliff in cliffs)
        {
            int passing = 0;
            for (int direction = 0; direction < 8; direction++)
            {
                bool authoritativeResult = ShootsThrough(cliff, direction);
                (int horizontal, int vertical) = GetDirectionStep(direction);
                Assert.Equal(
                    authoritativeResult,
                    LineOfSight.DoesCliffPermitShot(cliff, horizontal, vertical));
                if (authoritativeResult)
                {
                    passing++;
                }
            }

            Assert.Equal(3, passing);
        }
    }

    /// <summary>
    /// Fires across a single cliff tile from one of the eight compass directions.
    /// </summary>
    /// <param name="cliff">The cliff attribute on the tile in between.</param>
    /// <param name="direction">The direction index, where zero is north and two is east.</param>
    /// <returns>Whether the shot passes the cliff.</returns>
    private static bool ShootsThrough(TerrainAttribute cliff, int direction)
    {
        (int stepX, int stepY) = GetDirectionStep(direction);

        var map = new GameMap(40, 40);
        map.AssignRandomSeed(1);
        const int origin = 20;
        map.Tiles[origin + stepX, origin + stepY].Terrain = cliff;

        FixedVector2 from = TileCentre(origin, origin);
        FixedVector2 to = TileCentre(origin + (stepX * 2), origin + (stepY * 2));
        return new LineOfSight(map).IsClear(from, to, WeaponFlags.None);
    }

    /// <summary>Gets one of the eight compass direction steps used by the cliff table.</summary>
    /// <param name="direction">The direction index from zero through seven.</param>
    /// <returns>The corresponding unit horizontal and vertical direction.</returns>
    private static (int X, int Y) GetDirectionStep(int direction)
    {
        (int X, int Y)[] steps =
        [
            (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1),
        ];
        return steps[direction];
    }

    /// <summary>Adds one infantry unit at a pixel position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddUnit(GameMap map, int definitionId, int ownerId, int pixelX, int pixelY)
    {
        var unit = new Infantry(
            FixedVector2.FromPixels(pixelX, pixelY),
            maximumHitPoints: 450,
            ownerId,
            definitionId,
            spriteId: 212);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Gets the world position at the centre of one tile.</summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The centred world position.</returns>
    private static FixedVector2 TileCentre(int tileX, int tileY) =>
        FixedVector2.FromPixels(
            (tileX * MapTile.WidthInPixels) + (MapTile.WidthInPixels / 2),
            (tileY * MapTile.HeightInPixels) + (MapTile.HeightInPixels / 2));
}
