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
using GameCoreLib.Combat.Destruction;

namespace GameCoreLib.Combat;

/// <summary>Arms and detonates suicide charges on the simulation clock.</summary>
internal readonly struct SelfDestructSystem(GameMap map, ProjectileSystem projectiles, DamageResolver damageResolver)
{
    /// <summary>Arms one self-destruct weapon, or sets it off where its carrier stands.</summary>
    /// <param name="attacker">The entity whose weapon went off.</param>
    /// <param name="weapon">The self-destruct weapon descriptor.</param>
    /// <param name="impactPoint">The point the charge is aimed at.</param>
    /// <param name="index">The current spatial index used by the blast.</param>
    /// <remarks>
    /// Only the three recovered definitions play a preparation animation first. Any other
    /// carrier the weapon table may name goes off immediately rather than stopping the match,
    /// and a unit that is already committed is left to finish the sequence it started.
    /// </remarks>
    internal void ArmSelfDestruct(
        DamageableEntity attacker,
        WeaponDefinition weapon,
        FixedVector2 impactPoint,
        CombatTickIndex index)
    {
        if (attacker is not MobileEntity suicide || suicide.IsPreparingSuicide)
        {
            return;
        }

        if (SuicidePreparationCatalog.TryGet(suicide.DefinitionId, out int rawSelector, out _))
        {
            suicide.BeginSuicidePreparation(weapon.WeaponId, impactPoint, rawSelector);
            return;
        }

        DetonateSelfDestruct(suicide, weapon, impactPoint, index);
    }

    /// <summary>Advances and completes one direct suicide preparation sequence.</summary>
    /// <param name="suicide">The committed suicide infantry unit.</param>
    /// <param name="index">The current spatial index used by the final blast.</param>
    internal void AdvanceSuicidePreparation(MobileEntity suicide, CombatTickIndex index)
    {
        _ = SuicidePreparationCatalog.TryGet(suicide.DefinitionId, out _, out int durationTicks);
        suicide.AdvanceSuicidePreparation();
        if (suicide.SuicidePreparationElapsedTicks < durationTicks)
        {
            return;
        }

        DetonateSelfDestruct(
            suicide,
            WeaponCatalog.Get(suicide.SuicideWeaponId),
            suicide.SuicideTargetPosition ?? suicide.Position,
            index);
    }

    /// <summary>Sets off one self-destruct charge and kills the unit carrying it.</summary>
    /// <param name="suicide">The unit the charge takes with it.</param>
    /// <param name="weapon">The self-destruct weapon descriptor.</param>
    /// <param name="impactPoint">The point the charge goes off at.</param>
    /// <param name="index">The current spatial index used by the blast.</param>
    /// <remarks>
    /// The carrier is killed rather than removed, so its death runs through the destruction
    /// system like every other one: it is scored, it can set off what it was carrying, and it
    /// leaves the map from a finished sequence instead of from an unfinished one.
    /// </remarks>
    private void DetonateSelfDestruct(
        MobileEntity suicide,
        WeaponDefinition weapon,
        FixedVector2 impactPoint,
        CombatTickIndex index)
    {
        int veteranRank = suicide.VeteranRank;
        int[] damage = WeaponFireSystem.GetShotDamage(map.CombatBalance, suicide, weapon, veteranRank);
        var projectile = new Projectile(
            impactPoint,
            suicide.OwnerId,
            weapon.FlightSpriteId,
            weapon.WeaponId,
            suicide.Id,
            Guid.Empty,
            impactPoint,
            damage)
        {
            AnimationIndex = Math.Max(0, weapon.FlightAnimationIndex),
        };
        projectile.SetFlightProfile(0, 0);
        projectile.RestorePersistentState(DeterministicEntityId.Derive(
            suicide.Id,
            suicide.ShotSequence,
            DeterministicEntityId.ProjectileSalt));
        map.AddEntity(projectile);
        suicide.ShotSequence = unchecked(suicide.ShotSequence + 1);
        projectiles.Impact(projectile, weapon, index);

        if (!suicide.IsDestroyed)
        {
            damageResolver.Apply(suicide, suicide.HitPoints);
        }
    }
}
