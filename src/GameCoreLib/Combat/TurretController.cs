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
using GameCoreLib.Production;

namespace GameCoreLib.Combat;

/// <summary>
/// Turns an attached weapon sprite towards its current shot or vehicle-body direction.
/// </summary>
public sealed class TurretController
{
    /// <summary>
    /// The angular step a turret covers per simulation tick.
    /// </summary>
    public const int RotationStepPerTick = 9;

    /// <summary>
    /// Turns one entity's turret towards a target and reports whether it is on target.
    /// </summary>
    /// <param name="attacker">The entity whose turret rotates.</param>
    /// <param name="targetPosition">The point being tracked.</param>
    /// <returns>Whether the turret points at the target closely enough to fire.</returns>
    public static bool TrackTarget(GameEntity attacker, FixedVector2 targetPosition)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        if (attacker.SecondarySprite is not SecondarySpriteState turret)
        {
            TurnBodyTowards(attacker, targetPosition);
            return true;
        }

        byte desired = KkndDirectionAngle.FromVector(
            (targetPosition.X - attacker.Position.X).RawValue,
            (targetPosition.Y - attacker.Position.Y).RawValue,
            turret.Angle);
        SetAngle(turret, Rotate(turret.Angle, desired));
        return turret.Angle == desired;
    }

    /// <summary>Checks aim without turning again during another combat clock substep.</summary>
    internal static bool IsOnTarget(GameEntity attacker, FixedVector2 targetPosition) =>
        attacker.SecondarySprite is not SecondarySpriteState turret || turret.Angle == KkndDirectionAngle.FromVector(
            (targetPosition.X - attacker.Position.X).RawValue,
            (targetPosition.Y - attacker.Position.Y).RawValue, turret.Angle);

    /// <summary>
    /// Turns a unit without a weapon mount towards what it is shooting at.
    /// </summary>
    /// <param name="attacker">The entity that may have to turn.</param>
    /// <param name="targetPosition">The point being tracked.</param>
    private static void TurnBodyTowards(GameEntity attacker, FixedVector2 targetPosition)
    {
        if (attacker is not MobileEntity unit ||
            unit is Aircraft ||
            unit.Velocity != FixedVector2.Zero ||
            !UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition))
        {
            return;
        }

        byte desired = KkndDirectionAngle.FromVector(
            (targetPosition.X - attacker.Position.X).RawValue,
            (targetPosition.Y - attacker.Position.Y).RawValue,
            unit.BodyAngle);
        unit.TurnTowardsTarget(
            UnitTurning.StepToward(unit.BodyAngle, desired, UnitTurning.GetAnglePerTick(definition)));
    }

    /// <summary>
    /// Turns one vehicle's turret towards the direction of its body.
    /// </summary>
    /// <param name="vehicle">The vehicle whose turret follows its movement direction.</param>
    public static void TrackBody(Vehicle vehicle)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        if (vehicle.SecondarySprite is SecondarySpriteState turret)
        {
            SetAngle(turret, Rotate(turret.Angle, vehicle.BodyAngle));
        }
    }

    /// <summary>
    /// Stores one turret angle together with its rounded sixteen-way direction.
    /// </summary>
    /// <param name="turret">The attached weapon mount.</param>
    /// <param name="angle">The clockwise angle the mount now points at.</param>
    /// <remarks>
    /// A vehicle turret is drawn from a directional bank keyed by the angle, but a tower head
    /// is drawn from a raw MOBD direction table keyed by the sixteen-way slot. Both are kept
    /// in step here so no drawing path has to derive one from the other.
    /// </remarks>
    private static void SetAngle(SecondarySpriteState turret, byte angle)
    {
        turret.Angle = angle;
        turret.Direction = KkndDirectionAngle.ToSixteenDirection(angle);
    }

    /// <summary>
    /// Advances one angle towards another by at most one rotation step.
    /// </summary>
    /// <param name="current">The current angle.</param>
    /// <param name="desired">The angle being approached.</param>
    /// <returns>The angle after this tick.</returns>
    public static byte Rotate(byte current, byte desired)
    {
        int difference = ((desired - current + 384) % 256) - 128;
        if (Math.Abs(difference) <= RotationStepPerTick)
        {
            return desired;
        }

        return (byte)((current + (difference > 0 ? RotationStepPerTick : -RotationStepPerTick)) & 0xFF);
    }
}
