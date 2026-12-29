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
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Render;

/// <summary>
/// Selects exact definition- and state-specific directional animations for mobile entities.
/// </summary>
internal static class MobileEntityVisualResolver
{
    /// <summary>
    /// The smallest heading deviation that selects a banked-turn animation.
    /// </summary>
    private const int TurnBankThreshold = 16;

    /// <summary>
    /// Resolves the primary visual state of one mobile entity.
    /// </summary>
    /// <param name="entity">The mobile entity to resolve.</param>
    /// <param name="archive">The loaded CCS archive containing directional definitions.</param>
    /// <returns>The presentation-only visual selection.</returns>
    internal static MobileEntityVisualState Resolve(
        MobileEntity entity,
        GameSpriteArchive archive)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(archive);
        if (!archive.TryGetDirectionalAnimationSet(entity.DefinitionId, out GameSpriteDirectionalAnimationSet? set))
        {
            return CreatePersistedState(entity, entity.Velocity != FixedVector2.Zero);
        }

        return Resolve(entity, set);
    }

    /// <summary>
    /// Resolves the retained flight animation of a falling aircraft wreck.
    /// </summary>
    /// <param name="wreck">The falling wreck.</param>
    /// <param name="archive">The loaded directional-animation archive.</param>
    /// <returns>The presentation-only flight selection.</returns>
    internal static MobileEntityVisualState Resolve(
        FallingAircraftWreckEntity wreck,
        GameSpriteArchive archive)
    {
        ArgumentNullException.ThrowIfNull(wreck);
        ArgumentNullException.ThrowIfNull(archive);
        if (!archive.TryGetDirectionalAnimationSet(
                wreck.DefinitionId,
                out GameSpriteDirectionalAnimationSet? set) ||
            set.Primary.SpriteId != wreck.SpriteId ||
            !set.Primary.TryGetBank(
                GameSpriteDirectionalAnimationState.Flight,
                out GameSpriteDirectionalAnimationBank? bank) ||
            bank!.GetAnimationIndex(wreck.BodyAngle) is not int animationIndex)
        {
            return new MobileEntityVisualState(
                wreck.AnimationIndex,
                wreck.DirectionTableIndex,
                wreck.Direction,
                wreck.FrameIndex,
                IsAnimated: true);
        }

        return new MobileEntityVisualState(
            animationIndex,
            DirectionTableIndex: -1,
            Direction: 0,
            FrameIndex: 0,
            IsAnimated: true);
    }

    /// <summary>
    /// Resolves the primary visual state against one definition-specific animation set.
    /// </summary>
    /// <param name="entity">The mobile entity to resolve.</param>
    /// <param name="set">The matching directional animation set.</param>
    /// <returns>The presentation-only visual selection.</returns>
    internal static MobileEntityVisualState Resolve(
        MobileEntity entity,
        GameSpriteDirectionalAnimationSet set)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(set);
        if (set.DefinitionId != entity.DefinitionId || set.Primary.SpriteId != entity.SpriteId)
        {
            throw new InvalidOperationException(
                $"Directional-animation definition {set.DefinitionId} does not match mobile entity " +
                $"definition {entity.DefinitionId} and sprite {entity.SpriteId}.");
        }

        foreach (GameSpriteDirectionalAnimationState state in GetPrimaryStates(entity))
        {
            if (set.Primary.TryGetBank(state, out GameSpriteDirectionalAnimationBank? bank) &&
                bank!.GetAnimationIndex(entity.BodyAngle) is int animationIndex)
            {
                return new MobileEntityVisualState(
                    animationIndex,
                    DirectionTableIndex: -1,
                    Direction: 0,
                    FrameIndex: 0,
                    IsAnimated: IsAnimated(entity, state));
            }
        }

        throw new InvalidOperationException(
            $"Directional-animation definition {set.DefinitionId} has no animation for body " +
            $"angle 0x{entity.BodyAngle:X2} in its current state.");
    }

    /// <summary>
    /// Resolves the aiming or firing visual state of an attached mobile-unit sprite.
    /// </summary>
    /// <param name="entity">The owning mobile entity.</param>
    /// <param name="secondary">The attached sprite runtime state.</param>
    /// <param name="set">The matching directional animation set.</param>
    /// <returns>The presentation-only attached-sprite selection.</returns>
    internal static MobileEntityVisualState ResolveSecondary(
        MobileEntity entity,
        SecondarySpriteState secondary,
        GameSpriteDirectionalAnimationSet set)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(secondary);
        ArgumentNullException.ThrowIfNull(set);
        GameSpriteDirectionalAnimationLayer layer = set.Secondary
            ?? throw new InvalidOperationException(
                $"Directional-animation definition {set.DefinitionId} has no secondary layer.");
        if (set.DefinitionId != entity.DefinitionId || layer.SpriteId != secondary.SpriteId)
        {
            throw new InvalidOperationException(
                $"Directional-animation definition {set.DefinitionId} does not match attached sprite " +
                $"{secondary.SpriteId} of entity definition {entity.DefinitionId}.");
        }

        // A firing mount shows its own bank for as long as the shot lasts. That is also the
        // bank the muzzle offsets were taken from, so the drawn barrel and the shot agree.
        GameSpriteDirectionalAnimationState state = entity.IsFiring
            ? GameSpriteDirectionalAnimationState.Fire
            : GameSpriteDirectionalAnimationState.Normal;
        if (!layer.TryGetBank(state, out GameSpriteDirectionalAnimationBank? bank))
        {
            state = GameSpriteDirectionalAnimationState.Normal;
            bank = layer.GetBank(state);
        }

        int animationIndex = bank!.GetAnimationIndex(secondary.Angle)
            ?? throw new InvalidOperationException(
                $"Directional-animation definition {set.DefinitionId} has no secondary " +
                $"{state} animation for angle 0x{secondary.Angle:X2}.");
        return new MobileEntityVisualState(
            animationIndex,
            DirectionTableIndex: -1,
            Direction: 0,
            FrameIndex: 0,
            IsAnimated: true);
    }

    /// <summary>
    /// Resolves the normal or action animation of a modular-vehicle upper assembly.
    /// </summary>
    /// <param name="entity">The owning modular vehicle.</param>
    /// <param name="secondary">The attached upper sprite state.</param>
    /// <param name="set">The module-specific animation set.</param>
    /// <returns>The presentation-only upper-sprite selection.</returns>
    internal static MobileEntityVisualState ResolvePrototypeSecondary(
        MobileEntity entity,
        SecondarySpriteState secondary,
        GameSpritePrototypeAnimationSet set)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(secondary);
        ArgumentNullException.ThrowIfNull(set);
        if (set.Layer.SpriteId != secondary.SpriteId)
        {
            throw new InvalidOperationException(
                $"Prototype animation weapon {set.WeaponIndex} does not match attached sprite " +
                $"{secondary.SpriteId}.");
        }

        GameSpriteDirectionalAnimationState state = entity.IsFiring &&
            set.Layer.TryGetBank(GameSpriteDirectionalAnimationState.Fire, out _)
                ? GameSpriteDirectionalAnimationState.Fire
                : GameSpriteDirectionalAnimationState.Normal;
        GameSpriteDirectionalAnimationBank bank = set.Layer.GetBank(state);
        int animationIndex = bank.GetAnimationIndex(secondary.Angle)
            ?? throw new InvalidOperationException(
                $"Prototype animation weapon {set.WeaponIndex} has no {state} animation " +
                $"for angle 0x{secondary.Angle:X2}.");
        return new MobileEntityVisualState(
            animationIndex,
            DirectionTableIndex: -1,
            Direction: 0,
            FrameIndex: 0,
            IsAnimated: true);
    }

    /// <summary>
    /// Gets the animation-bank states of one entity in falling order of preference.
    /// </summary>
    /// <param name="entity">The mobile entity to inspect.</param>
    /// <returns>The candidate directional animation-bank states.</returns>
    private static IEnumerable<GameSpriteDirectionalAnimationState> GetPrimaryStates(
        MobileEntity entity)
    {
        if (entity is Aircraft aircraft)
        {
            switch (aircraft.FlightState)
            {
                case AircraftFlightState.Parked:
                    yield return GameSpriteDirectionalAnimationState.Parked;
                    break;

                case AircraftFlightState.TakingOff:
                    yield return GameSpriteDirectionalAnimationState.Takeoff;
                    break;

                case AircraftFlightState.Landing:
                    yield return GameSpriteDirectionalAnimationState.Landing;
                    break;

                case AircraftFlightState.Flying
                    when GetTurnState(aircraft) is GameSpriteDirectionalAnimationState turnState:
                    yield return turnState;
                    break;
            }

            yield return GameSpriteDirectionalAnimationState.Flight;
            yield break;
        }

        // A unit whose weapon is its whole body shows its attack animation while it fires;
        // that is also the animation the muzzle offsets were taken from. An idle unit holding
        // its attack image shows the same bank without firing. Definitions without an attack
        // bank fall through to the states below.
        if (entity.IsFiring ||
            entity is Infantry { IdlePoseKind: UnitIdlePoseKind.AttackPose })
        {
            yield return GameSpriteDirectionalAnimationState.Attack;
        }

        if (entity.Velocity != FixedVector2.Zero)
        {
            yield return GameSpriteDirectionalAnimationState.Move;
            yield break;
        }

        yield return entity is Infantry
            ? GameSpriteDirectionalAnimationState.Idle
            : GameSpriteDirectionalAnimationState.IdleOrTurn;
    }

    /// <summary>
    /// Gets the banked-turn state of an aircraft that still has to change its heading.
    /// </summary>
    /// <param name="aircraft">The cruising aircraft to inspect.</param>
    /// <returns>The turn state, or <see langword="null"/> while the aircraft flies straight.</returns>
    private static GameSpriteDirectionalAnimationState? GetTurnState(Aircraft aircraft)
    {
        if (aircraft.NavigationPath.Count == 0)
        {
            return null;
        }

        FixedVector2 waypoint = aircraft.NavigationPath[0];
        long dx = waypoint.X.RawValue - aircraft.Position.X.RawValue;
        long dy = waypoint.Y.RawValue - aircraft.Position.Y.RawValue;
        if (dx == 0 && dy == 0)
        {
            return null;
        }

        byte desiredAngle = KkndDirectionAngle.FromVector(dx, dy, aircraft.BodyAngle);
        int difference = UnitTurning.GetSignedDifference(aircraft.BodyAngle, desiredAngle);
        if (Math.Abs(difference) < TurnBankThreshold)
        {
            return null;
        }

        return difference > 0
            ? GameSpriteDirectionalAnimationState.TurnRight
            : GameSpriteDirectionalAnimationState.TurnLeft;
    }

    /// <summary>
    /// Gets whether the resolved animation bank advances with its own MOBD timing.
    /// </summary>
    /// <param name="entity">The mobile entity to inspect.</param>
    /// <param name="state">The animation-bank state that was resolved for it.</param>
    /// <returns>Whether the resolved animation plays.</returns>
    private static bool IsAnimated(
        MobileEntity entity,
        GameSpriteDirectionalAnimationState state)
    {
        // Keep the held attack pose on its first frame.
        if (state == GameSpriteDirectionalAnimationState.Attack &&
            entity is Infantry { IdlePoseKind: UnitIdlePoseKind.AttackPose })
        {
            return false;
        }

        return entity is not Aircraft { IsAirborne: false } ||
            state != GameSpriteDirectionalAnimationState.Flight;
    }

    /// <summary>
    /// Copies an entity's persisted visual selection when no matching definition exists.
    /// </summary>
    /// <param name="entity">The mobile entity containing fallback visual state.</param>
    /// <param name="isAnimated">Whether the fallback animation advances.</param>
    /// <returns>The fallback presentation state.</returns>
    private static MobileEntityVisualState CreatePersistedState(
        MobileEntity entity,
        bool isAnimated) =>
        new(
            entity.AnimationIndex,
            entity.DirectionTableIndex,
            entity.Direction,
            entity.FrameIndex,
            isAnimated);
}
