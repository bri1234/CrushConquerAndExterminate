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

namespace GameCoreLib.Combat;

/// <summary>Initializes and samples projectile trajectories for each weapon family.</summary>
internal static class ProjectileFlightController
{
    private const int OriginalTicksPerSecond = 30;
    private const int SimulationTicksPerSecond = GameRules.TicksPerSecond;

    /// <summary>Game speed at normal pace.</summary>
    private const int OriginalGameSpeed = 512;

    /// <summary>Fixed-point scale for applying the game speed.</summary>
    private const int OriginalGameSpeedScale = 256;

    /// <summary>Shift applied before dividing distance by speed.</summary>
    private const int OriginalDistanceShift = 4;

    /// <summary>Determines whether a weapon creates a projectile that advances through space.</summary>
    /// <param name="weapon">The weapon to classify.</param>
    /// <returns>Whether its state machine contains a flight phase.</returns>
    internal static bool HasFlightPhase(WeaponDefinition weapon)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        return weapon.Kind switch
        {
            ProjectileKind.Direct or ProjectileKind.Arc or ProjectileKind.Homing or
                ProjectileKind.Bomb or ProjectileKind.PlasmaArc => weapon.RawFlightSpeed > 0,
            ProjectileKind.SalvoArc => weapon.FlightParameters.Parameter2C > 0,
            _ => false,
        };
    }

    /// <summary>Assigns flight duration and the vertical profile of a newly created shot.</summary>
    /// <param name="projectile">The projectile to initialize.</param>
    /// <param name="weapon">The weapon that created it.</param>
    /// <param name="launchHeightInPixels">The launch height above the ground.</param>
    /// <param name="impactHeightInPixels">The height at which damage is applied.</param>
    internal static void Initialize(
        Projectile projectile,
        WeaponDefinition weapon,
        int launchHeightInPixels,
        int impactHeightInPixels)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        ArgumentNullException.ThrowIfNull(weapon);

        int originalSteps = GetOriginalFlightSteps(projectile, weapon);
        int originalTicks = ToOriginalTicks(originalSteps);
        int simulationTicks = originalTicks == 0
            ? 0
            : Math.Max(
                1,
                checked((originalTicks * SimulationTicksPerSecond +
                    OriginalTicksPerSecond - 1) / OriginalTicksPerSecond));

        // The vertical profile keeps the step count: the sprite update doubles velocity and
        // acceleration alike, so the apex is the same as if one step took one tick.
        // A near-vertical bomb still needs time to fall even with zero ground travel.
        if (weapon.Kind == ProjectileKind.Bomb && launchHeightInPixels > 0)
        {
            simulationTicks = Math.Max(simulationTicks, SimulationTicksPerSecond / 2);
        }

        int apexHeight = GetApexHeightInPixels(weapon, originalSteps);
        projectile.SetFlightProfile(
            simulationTicks,
            apexHeight,
            launchHeightInPixels,
            impactHeightInPixels);
    }

    /// <summary>Gets the next sampled position of a non-guided travelling shot.</summary>
    /// <param name="projectile">The projectile being advanced.</param>
    /// <param name="weapon">Its weapon definition.</param>
    /// <returns>The deterministic position for the following simulation tick.</returns>
    internal static FixedVector2 GetNextPosition(Projectile projectile, WeaponDefinition weapon)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        ArgumentNullException.ThrowIfNull(weapon);
        int total = projectile.TotalFlightTicks;
        int elapsed = Math.Min(total, projectile.ElapsedTicks + 1);
        if (total <= 0 || elapsed >= total)
        {
            return projectile.TargetPosition;
        }

        return weapon.Kind switch
        {
            ProjectileKind.SalvoArc => Interpolate(
                projectile.LaunchPosition,
                projectile.TargetPosition,
                (long)elapsed * elapsed,
                (long)total * total),
            ProjectileKind.PlasmaArc => InterpolatePlasmaArc(
                projectile.LaunchPosition,
                projectile.TargetPosition,
                elapsed,
                total),
            _ => Interpolate(
                projectile.LaunchPosition,
                projectile.TargetPosition,
                elapsed,
                total),
        };
    }

    /// <summary>Calculates the state-machine duration before time-base conversion.</summary>
    private static int GetOriginalFlightSteps(Projectile projectile, WeaponDefinition weapon)
    {
        if (!HasFlightPhase(weapon))
        {
            return 0;
        }

        int distance = CombatGeometry.DistanceInWorldUnits(
            projectile.LaunchPosition,
            projectile.TargetPosition);
        if (weapon.Kind == ProjectileKind.SalvoArc)
        {
            int acceleration = weapon.FlightParameters.Parameter2C;
            long distanceAtOriginalPrecision = distance >> 4;
            long squaredDuration = Math.Max(
                1,
                checked((distanceAtOriginalPrecision / acceleration) << 5));
            return Math.Max(1, checked((int)IntegerMath.Sqrt(squaredDuration)));
        }

        // The simulation divides both values by sixteen first and truncates, so a shot that is barely out of the
        // muzzle still needs its one step.
        return Math.Max(1, (distance >> OriginalDistanceShift) /
            Math.Max(1, weapon.RawFlightSpeed >> OriginalDistanceShift));
    }

    /// <summary>Converts flight steps to combat ticks.</summary>
    /// <param name="originalSteps">The duration in steps, or zero for no flight phase.</param>
    /// <returns>The duration in 30 Hz ticks, or zero for no flight phase.</returns>
    private static int ToOriginalTicks(int originalSteps)
    {
        if (originalSteps == 0)
        {
            return 0;
        }

        return Math.Max(1, checked(originalSteps * OriginalGameSpeedScale / OriginalGameSpeed));
    }

    /// <summary>Derives the apex produced by the vertical velocity and duration.</summary>
    private static int GetApexHeightInPixels(WeaponDefinition weapon, int originalSteps)
    {
        if (weapon.Kind is not (ProjectileKind.Arc or ProjectileKind.SalvoArc) || originalSteps == 0)
        {
            return 0;
        }

        int initialVelocity = Math.Max(0, weapon.FlightParameters.Parameter30);
        long apexInWorldUnits = (long)initialVelocity * originalSteps / 4;
        return checked((int)(apexInWorldUnits / CombatGeometry.WorldUnitsPerPixel));
    }

    /// <summary>Interpolates a point using one non-negative rational progress value.</summary>
    private static FixedVector2 Interpolate(
        FixedVector2 from,
        FixedVector2 to,
        long numerator,
        long denominator)
    {
        long deltaX = to.X.RawValue - from.X.RawValue;
        long deltaY = to.Y.RawValue - from.Y.RawValue;
        return FixedVector2.FromRaw(
            checked(from.X.RawValue + (long)((Int128)deltaX * numerator / denominator)),
            checked(from.Y.RawValue + (long)((Int128)deltaY * numerator / denominator)));
    }

    /// <summary>Samples the plasma family's curved horizontal path.</summary>
    private static FixedVector2 InterpolatePlasmaArc(
        FixedVector2 from,
        FixedVector2 to,
        int elapsed,
        int total)
    {
        long deltaX = to.X.RawValue - from.X.RawValue;
        long deltaY = to.Y.RawValue - from.Y.RawValue;
        long remaining = total - elapsed;
        long denominator = (long)total * total;
        Int128 curveFactor = (Int128)elapsed * remaining;
        long x = checked(from.X.RawValue +
            (long)((Int128)deltaX * elapsed / total) -
            (long)((Int128)deltaY * curveFactor / (2 * denominator)));
        long y = checked(from.Y.RawValue +
            (long)((Int128)deltaY * elapsed / total) +
            (long)((Int128)deltaX * curveFactor / (2 * denominator)));
        return FixedVector2.FromRaw(x, y);
    }
}
