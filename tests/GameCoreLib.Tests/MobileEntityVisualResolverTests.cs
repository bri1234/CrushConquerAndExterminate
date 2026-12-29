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
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies exact definition- and state-specific directional animation selection.
/// </summary>
public sealed class MobileEntityVisualResolverTests
{
    /// <summary>
    /// Resolves the Mechanoids movement bank without assuming geometrically ordered animation indices.
    /// </summary>
    /// <param name="angle">The clockwise body angle.</param>
    /// <param name="expectedAnimationIndex">The mapped movement animation.</param>
    [Theory]
    [InlineData(0x00, 8)]
    [InlineData(0x20, 9)]
    [InlineData(0x40, 11)]
    [InlineData(0x60, 13)]
    [InlineData(0x80, 15)]
    [InlineData(0xA0, 14)]
    [InlineData(0xC0, 12)]
    [InlineData(0xE0, 10)]
    public void MechanoidsMovementUsesAnalyzedBank(int angle, int expectedAnimationIndex)
    {
        var entity = new Infantry(FixedVector2.Zero, 100, 1, 8, 138)
        {
            BodyAngle = checked((byte)angle),
        };
        entity.ApplyMovement(
            FixedVector2.FromPixels(1, 0),
            FixedVector2.FromPixels(1, 0),
            entity.BodyAngle);
        GameSpriteDirectionalAnimationSet set = CreateSet(
            entity.DefinitionId,
            entity.SpriteId,
            new GameSpriteDirectionalAnimationBank(
                GameSpriteDirectionalAnimationState.Move,
                [8, 9, 11, 13, 15, 14, 12, 10]));

        MobileEntityVisualState visual = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(expectedAnimationIndex, visual.AnimationIndex);
        Assert.Equal(-1, visual.DirectionTableIndex);
        Assert.True(visual.IsAnimated);
    }

    /// <summary>
    /// Resolves all non-linear Pteranodon flight directions from its bank.
    /// </summary>
    /// <param name="angle">The clockwise body angle.</param>
    /// <param name="expectedAnimationIndex">The mapped flight animation.</param>
    [Theory]
    [InlineData(0x00, 7)]
    [InlineData(0x20, 6)]
    [InlineData(0x40, 4)]
    [InlineData(0x60, 2)]
    [InlineData(0x80, 0)]
    [InlineData(0xA0, 1)]
    [InlineData(0xC0, 3)]
    [InlineData(0xE0, 5)]
    public void PteranodonFlightUsesAnalyzedBank(int angle, int expectedAnimationIndex)
    {
        var entity = new Aircraft(FixedVector2.Zero, 100, 1, 125, 28)
        {
            BodyAngle = checked((byte)angle),
        };
        entity.RestoreFlightState(
            AircraftFlightState.Flying,
            AircraftFlightRules.CruiseHeight,
            flightStateElapsedTicks: 0);
        GameSpriteDirectionalAnimationSet set = CreateSet(
            entity.DefinitionId,
            entity.SpriteId,
            new GameSpriteDirectionalAnimationBank(
                GameSpriteDirectionalAnimationState.Flight,
                [7, 6, 4, 2, 0, 1, 3, 5]));

        MobileEntityVisualState visual = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(expectedAnimationIndex, visual.AnimationIndex);
    }

    /// <summary>
    /// Uses the sixteen-direction standing bank of a stopped vehicle and keeps it running.
    /// </summary>
    /// <remarks>
    /// The stand bank plays with its own MOBD timing, which is what makes the long stand
    /// sequences of the Interceptor, the Radiator, and the Plasma Fortress move
    /// without driving. A single-frame stand sequence stays static on its own.
    /// </remarks>
    [Fact]
    public void StoppedVehicleUsesIdleOrTurnBank()
    {
        var entity = new Vehicle(FixedVector2.Zero, 100, 1, 52, 226)
        {
            BodyAngle = 0x30,
        };
        GameSpriteDirectionalAnimationSet set = CreateSet(
            entity.DefinitionId,
            entity.SpriteId,
            new GameSpriteDirectionalAnimationBank(
                GameSpriteDirectionalAnimationState.IdleOrTurn,
                Enumerable.Range(20, 16).Select(index => (int?)index)));

        MobileEntityVisualState visual = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(23, visual.AnimationIndex);
        Assert.True(visual.IsAnimated);
    }

    /// <summary>
    /// Resolves an attached weapon from its independent sixteen-way angle.
    /// </summary>
    [Fact]
    public void SecondarySpriteUsesIndependentAngle()
    {
        var entity = new Vehicle(FixedVector2.Zero, 100, 1, 52, 226)
        {
            BodyAngle = 0x00,
        };
        var secondary = new SecondarySpriteState(239)
        {
            Angle = 0x40,
        };
        var set = new GameSpriteDirectionalAnimationSet(
            52,
            new GameSpriteDirectionalAnimationLayer(
                226,
                [new GameSpriteDirectionalAnimationBank(
                    GameSpriteDirectionalAnimationState.IdleOrTurn,
                    Enumerable.Range(0, 16).Select(index => (int?)index))]),
            new GameSpriteDirectionalAnimationLayer(
                239,
                [new GameSpriteDirectionalAnimationBank(
                    GameSpriteDirectionalAnimationState.Normal,
                    [0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1])]));

        MobileEntityVisualState visual = MobileEntityVisualResolver.ResolveSecondary(
            entity,
            secondary,
            set);

        Assert.Equal(8, visual.AnimationIndex);
    }

    /// <summary>
    /// Rejects an unavailable directional slot instead of selecting a neighboring animation.
    /// </summary>
    [Fact]
    public void MissingDirectionalSlotIsRejected()
    {
        var entity = new Aircraft(FixedVector2.Zero, 100, 1, 124, 178)
        {
            BodyAngle = 0,
        };
        GameSpriteDirectionalAnimationSet set = CreateSet(
            entity.DefinitionId,
            entity.SpriteId,
            new GameSpriteDirectionalAnimationBank(
                GameSpriteDirectionalAnimationState.Parked,
                [null, null, null, null, null, null, 1, null, null, null, 2, null, null, null, null, null]));

        Assert.Throws<InvalidOperationException>(() =>
            MobileEntityVisualResolver.Resolve(entity, set));
    }

    /// <summary>
    /// Selects the takeoff and landing banks of the stage an aircraft is currently in.
    /// </summary>
    /// <param name="flightState">The current flight stage.</param>
    /// <param name="expectedAnimationIndex">The animation of the matching bank.</param>
    [Theory]
    [InlineData(AircraftFlightState.Parked, 46)]
    [InlineData(AircraftFlightState.TakingOff, 54)]
    [InlineData(AircraftFlightState.Landing, 54)]
    [InlineData(AircraftFlightState.Flying, 44)]
    public void AircraftStagesSelectTheirOwnBank(
        AircraftFlightState flightState,
        int expectedAnimationIndex)
    {
        var entity = new Aircraft(FixedVector2.Zero, 100, 1, 124, 180)
        {
            BodyAngle = 0x60,
        };
        entity.RestoreFlightState(
            flightState,
            flightState == AircraftFlightState.Parked
                ? Fixed64.Zero
                : AircraftFlightRules.CruiseHeight,
            flightStateElapsedTicks: 0);
        var set = new GameSpriteDirectionalAnimationSet(
            entity.DefinitionId,
            new GameSpriteDirectionalAnimationLayer(
                entity.SpriteId,
                [
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Flight,
                        [0, 4, 12, 20, 28, 36, 44, 56, 64, 57, 45, 37, 29, 21, 13, 5]),
                    CreateApproachBank(GameSpriteDirectionalAnimationState.Parked, 46, 47),
                    CreateApproachBank(GameSpriteDirectionalAnimationState.Takeoff, 54, 55),
                    CreateApproachBank(GameSpriteDirectionalAnimationState.Landing, 54, 55),
                ]),
            secondary: null);

        MobileEntityVisualState visual = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(expectedAnimationIndex, visual.AnimationIndex);
        Assert.True(visual.IsAnimated);
    }

    /// <summary>
    /// Falls back to the flight bank of an aircraft without dedicated turn animations.
    /// </summary>
    [Fact]
    public void MissingTurnBankFallsBackToTheFlightBank()
    {
        var entity = new Aircraft(FixedVector2.Zero, 100, 1, 125, 28)
        {
            BodyAngle = 0x00,
        };
        entity.RestoreFlightState(
            AircraftFlightState.Flying,
            AircraftFlightRules.CruiseHeight,
            flightStateElapsedTicks: 0);
        entity.SetNavigationPath([FixedVector2.FromPixels(0, 128)]);
        GameSpriteDirectionalAnimationSet set = CreateSet(
            entity.DefinitionId,
            entity.SpriteId,
            new GameSpriteDirectionalAnimationBank(
                GameSpriteDirectionalAnimationState.Flight,
                [7, 6, 4, 2, 0, 1, 3, 5]));

        MobileEntityVisualState visual = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(7, visual.AnimationIndex);
        Assert.True(visual.IsAnimated);
    }

    /// <summary>
    /// Keeps a grounded aircraft still while it borrows the flight bank it has no parked bank for.
    /// </summary>
    [Fact]
    public void AParkedAircraftWithoutAParkedBankDoesNotBeatItsWings()
    {
        var entity = new Aircraft(FixedVector2.Zero, 100, 1, 125, 28)
        {
            BodyAngle = 0x00,
        };
        entity.RestoreFlightState(
            AircraftFlightState.Parked,
            Fixed64.Zero,
            flightStateElapsedTicks: 0);
        GameSpriteDirectionalAnimationSet set = CreateSet(
            entity.DefinitionId,
            entity.SpriteId,
            new GameSpriteDirectionalAnimationBank(
                GameSpriteDirectionalAnimationState.Flight,
                [7, 6, 4, 2, 0, 1, 3, 5]));

        MobileEntityVisualState visual = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(7, visual.AnimationIndex);
        Assert.False(visual.IsAnimated);
    }

    /// <summary>
    /// Banks into the turn an aircraft still has to fly toward its next waypoint.
    /// </summary>
    /// <param name="waypointOffsetX">The horizontal offset of the next waypoint.</param>
    /// <param name="expectedAnimationIndex">The animation of the expected turn bank.</param>
    [Theory]
    [InlineData(128, 200)]
    [InlineData(-128, 100)]
    public void CruisingAircraftUsesItsBankedTurnAnimation(
        int waypointOffsetX,
        int expectedAnimationIndex)
    {
        var entity = new Aircraft(FixedVector2.Zero, 100, 1, 124, 180)
        {
            BodyAngle = 0x00,
        };
        entity.RestoreFlightState(
            AircraftFlightState.Flying,
            AircraftFlightRules.CruiseHeight,
            flightStateElapsedTicks: 0);
        entity.SetNavigationPath([FixedVector2.FromPixels(waypointOffsetX, 0)]);
        var set = new GameSpriteDirectionalAnimationSet(
            entity.DefinitionId,
            new GameSpriteDirectionalAnimationLayer(
                entity.SpriteId,
                [
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Flight,
                        Enumerable.Repeat((int?)0, 16)),
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.TurnLeft,
                        Enumerable.Repeat((int?)100, 16)),
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.TurnRight,
                        Enumerable.Repeat((int?)200, 16)),
                ]),
            secondary: null);

        MobileEntityVisualState visual = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(expectedAnimationIndex, visual.AnimationIndex);
    }

    /// <summary>
    /// Plays the attack animation of a standing unit while it fires, not its idle animation.
    /// </summary>
    [Fact]
    public void AFiringGroundUnitPlaysItsAttackBank()
    {
        var entity = new Infantry(FixedVector2.Zero, 100, 1, 8, 138)
        {
            BodyAngle = 0x40,
        };
        GameSpriteDirectionalAnimationSet set = new(
            entity.DefinitionId,
            new GameSpriteDirectionalAnimationLayer(
                entity.SpriteId,
                [
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Attack,
                        [16, 17, 19, 21, 23, 22, 20, 18]),
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Idle,
                        [0, 1, 3, 5, 7, 6, 4, 2]),
                ]),
            secondary: null);

        MobileEntityVisualState idle = MobileEntityVisualResolver.Resolve(entity, set);
        entity.FiringTicks = 2;
        MobileEntityVisualState firing = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(3, idle.AnimationIndex);
        Assert.True(idle.IsAnimated);
        Assert.Equal(19, firing.AnimationIndex);
        Assert.True(firing.IsAnimated);
    }

    /// <summary>
    /// Shows the frozen attack image of a unit that holds it while standing around.
    /// </summary>
    [Fact]
    public void AHeldAttackImageStandsStillOnItsAttackBank()
    {
        var entity = new Infantry(FixedVector2.Zero, 100, 1, 9, 211)
        {
            BodyAngle = 0x40,
        };
        GameSpriteDirectionalAnimationSet set = new(
            entity.DefinitionId,
            new GameSpriteDirectionalAnimationLayer(
                entity.SpriteId,
                [
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Attack,
                        [8, 9, 10, 11, 12, 13, 14, 15]),
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Idle,
                        [16, 17, 19, 23, 21, 22, 20, 18]),
                ]),
            secondary: null);

        MobileEntityVisualState standing = MobileEntityVisualResolver.Resolve(entity, set);
        entity.BeginIdleAttackPose();
        MobileEntityVisualState holding = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(19, standing.AnimationIndex);
        Assert.True(standing.IsAnimated);
        Assert.Equal(10, holding.AnimationIndex);
        Assert.Equal(0, holding.FrameIndex);
        Assert.False(holding.IsAnimated);
    }

    /// <summary>
    /// Keeps the idle animation of a unit whose definition has no attack bank.
    /// </summary>
    [Fact]
    public void AFiringUnitWithoutAnAttackBankKeepsItsIdleAnimation()
    {
        var entity = new Infantry(FixedVector2.Zero, 100, 1, 8, 138)
        {
            BodyAngle = 0x40,
            FiringTicks = 2,
        };
        GameSpriteDirectionalAnimationSet set = CreateSet(
            entity.DefinitionId,
            entity.SpriteId,
            new GameSpriteDirectionalAnimationBank(
                GameSpriteDirectionalAnimationState.Idle,
                [0, 1, 3, 5, 7, 6, 4, 2]));

        MobileEntityVisualState visual = MobileEntityVisualResolver.Resolve(entity, set);

        Assert.Equal(3, visual.AnimationIndex);
    }

    /// <summary>
    /// Switches an attached weapon mount to its firing bank for the length of the shot.
    /// </summary>
    [Fact]
    public void AFiringWeaponMountPlaysItsFireBank()
    {
        var entity = new Vehicle(FixedVector2.Zero, 1200, 1, 69, 152)
        {
            SecondarySprite = new SecondarySpriteState(164) { Angle = 0x40 },
        };
        GameSpriteDirectionalAnimationSet set = new(
            entity.DefinitionId,
            new GameSpriteDirectionalAnimationLayer(
                entity.SpriteId,
                [
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.IdleOrTurn,
                        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15]),
                ]),
            new GameSpriteDirectionalAnimationLayer(
                164,
                [
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Normal,
                        [0, 1, 3, 5, 7, 9, 11, 13, 15, 14, 12, 10, 8, 6, 4, 2]),
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Fire,
                        [16, 17, 19, 21, 23, 25, 27, 29, 31, 30, 28, 26, 24, 22, 20, 18]),
                ]));

        MobileEntityVisualState aiming = MobileEntityVisualResolver.ResolveSecondary(
            entity,
            entity.SecondarySprite!,
            set);
        entity.FiringTicks = 2;
        MobileEntityVisualState firing = MobileEntityVisualResolver.ResolveSecondary(
            entity,
            entity.SecondarySprite!,
            set);

        Assert.Equal(7, aiming.AnimationIndex);
        Assert.True(aiming.IsAnimated);
        Assert.Equal(23, firing.AnimationIndex);
        Assert.True(firing.IsAnimated);
    }

    /// <summary>
    /// Uses the configured prototype upper bank and switches to its action bank while firing.
    /// </summary>
    [Fact]
    public void PrototypeUpperUsesItsIndependentNormalAndFireBanks()
    {
        var entity = new Vehicle(FixedVector2.Zero, 1500, 1, 133, 195)
        {
            SecondarySprite = new SecondarySpriteState(197) { Angle = 0x40 },
        };
        var set = new GameSpritePrototypeAnimationSet(
            12,
            new GameSpriteDirectionalAnimationLayer(
                197,
                [
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Normal,
                        [0, 2, 4, 6, 8, 10, 12, 14, 15, 13, 11, 9, 7, 5, 3, 1]),
                    new GameSpriteDirectionalAnimationBank(
                        GameSpriteDirectionalAnimationState.Fire,
                        [16, 18, 20, 22, 24, 26, 28, 30, 31, 29, 27, 25, 23, 21, 19, 17]),
                ]));

        MobileEntityVisualState normal = MobileEntityVisualResolver.ResolvePrototypeSecondary(
            entity,
            entity.SecondarySprite,
            set);
        entity.FiringTicks = 2;
        MobileEntityVisualState firing = MobileEntityVisualResolver.ResolvePrototypeSecondary(
            entity,
            entity.SecondarySprite,
            set);

        Assert.Equal(8, normal.AnimationIndex);
        Assert.Equal(24, firing.AnimationIndex);
        Assert.True(normal.IsAnimated);
        Assert.True(firing.IsAnimated);
    }

    /// <summary>
    /// Creates a bank that only contains the two landing approach directions.
    /// </summary>
    /// <param name="state">The bank state.</param>
    /// <param name="southEastAnimationIndex">The south-east animation.</param>
    /// <param name="southWestAnimationIndex">The south-west animation.</param>
    /// <returns>The sixteen-direction bank with two used slots.</returns>
    private static GameSpriteDirectionalAnimationBank CreateApproachBank(
        GameSpriteDirectionalAnimationState state,
        int southEastAnimationIndex,
        int southWestAnimationIndex)
    {
        int?[] animations = new int?[16];
        animations[6] = southEastAnimationIndex;
        animations[10] = southWestAnimationIndex;
        return new GameSpriteDirectionalAnimationBank(state, animations);
    }

    /// <summary>
    /// Creates one primary-only directional animation set.
    /// </summary>
    /// <param name="definitionId">The object-definition identifier.</param>
    /// <param name="spriteId">The primary sprite identifier.</param>
    /// <param name="bank">The only state bank.</param>
    /// <returns>The directional animation set.</returns>
    private static GameSpriteDirectionalAnimationSet CreateSet(
        int definitionId,
        int spriteId,
        GameSpriteDirectionalAnimationBank bank) =>
        new(
            definitionId,
            new GameSpriteDirectionalAnimationLayer(spriteId, [bank]),
            secondary: null);
}
