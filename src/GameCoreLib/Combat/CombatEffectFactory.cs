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
using GameCoreLib.Map;

namespace GameCoreLib.Combat;

/// <summary>Adds each weapon effect to the map at the firing event.</summary>
internal readonly struct CombatEffectFactory(GameMap map)
{
    /// <summary>The number of animation frames in a directed flame jet.</summary>
    /// <remarks>
    /// Sprites 98 and 99 hold sixteen directions of ten frames each; the frame count is not
    /// part of the generated weapon table because a direction bank carries no length.
    /// </remarks>
    private const int FlameJetFrameCount = 10;

    /// <summary>
    /// Adds the visible bolt of a beam shot.
    /// </summary>
    /// <param name="attacker">The firing entity.</param>
    /// <param name="launchPoint">The muzzle the bolt leaves from.</param>
    /// <param name="projectile">The shot that carries the impact point.</param>
    /// <param name="weapon">The beam weapon being fired.</param>
    /// <param name="target">What the beam is aimed at.</param>
    internal void AddBeamEffect(
        DamageableEntity attacker,
        FixedVector2 launchPoint,
        Projectile projectile,
        WeaponDefinition weapon,
        AttackTarget target)
    {
        FixedVector2[] nodes = BeamGeometry.CreateNodes(
            attacker,
            launchPoint,
            projectile.TargetPosition);
        var beam = new BeamEffectEntity(
            launchPoint,
            attacker.OwnerId,
            nodes,
            weapon.BeamStyle,
            target.TargetClass == DamageClass.Building
                ? BeamEffectEntity.BuildingDurationTicks
                : BeamEffectEntity.DefaultDurationTicks);
        beam.RestorePersistentState(DeterministicEntityId.Derive(
            projectile.Id,
            0,
            DeterministicEntityId.BeamSalt));
        map.AddEntity(beam);
    }

    /// <summary>
    /// Adds the directed jet of a flame weapon.
    /// </summary>
    /// <param name="attacker">The firing entity.</param>
    /// <param name="launchPoint">The nozzle the jet leaves from.</param>
    /// <param name="projectile">The shot that carries the aim direction.</param>
    /// <param name="weapon">The flame weapon being fired.</param>
    /// <remarks>
    /// A flame weapon has no impact effect of its own: the jet itself is what is seen, drawn
    /// from the sixteen-way bank in the direction it was fired.
    /// </remarks>
    internal void AddFlameJet(
        DamageableEntity attacker,
        FixedVector2 launchPoint,
        Projectile projectile,
        WeaponDefinition weapon)
    {
        if (weapon.FlightSpriteId < 0 || !weapon.HasFlightDirectionBank)
        {
            return;
        }

        var jet = new VisualEffectEntity(
            launchPoint,
            attacker.OwnerId,
            weapon.FlightSpriteId,
            weapon.GetFlightAnimationIndex(projectile.Direction),
            FlameJetFrameCount);
        jet.RestorePersistentState(DeterministicEntityId.Derive(
            projectile.Id,
            0,
            DeterministicEntityId.FlameJetSalt));
        map.AddEntity(jet);
    }

    /// <summary>
    /// Adds the expanding procedural ring of a wave weapon.
    /// </summary>
    /// <param name="projectile">The shot carrying the impact position.</param>
    /// <param name="weapon">The wave weapon.</param>
    internal void AddWaveEffect(Projectile projectile, WeaponDefinition weapon)
    {
        int durationTicks = VisualEffectEntity.ToDurationTicks(
            Math.Max(1, weapon.ImpactFrameCount));
        var wave = new WaveEffectEntity(
            projectile.TargetPosition,
            projectile.OwnerId,
            Math.Max(MapTile.WidthInPixels, weapon.SplashRadiusInPixels * 4),
            durationTicks);
        wave.RestorePersistentState(DeterministicEntityId.Derive(
            projectile.Id,
            0,
            DeterministicEntityId.WaveSalt));
        map.AddEntity(wave);
    }
}
