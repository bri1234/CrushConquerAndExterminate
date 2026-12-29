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

using GameCoreLib.Combat.Destruction;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.Production;

namespace GameCoreLib.Combat;

/// <summary>
/// Detonates what a destroyed entity was carrying or falling with.
/// </summary>
/// <remarks>
/// Two deaths are dangerous to everyone nearby: an aircraft shot down in flight comes back to
/// earth and explodes on impact, and a vehicle carrying a demolition charge sets it off. The
/// crash is the heaviest single blast in the game against infantry, which makes intercepting
/// an aircraft over one's own troops a bad idea.
/// </remarks>
public sealed class WreckageSystem
{
    /// <summary>The number of aftermath ticks between two visible crash explosions.</summary>
    private const int AftermathExplosionIntervalTicks = 5;

    /// <summary>The vertical speed of a definition the unit table does not carry.</summary>
    private static readonly IReadOnlyDictionary<int, int> FallbackMovementSpeeds =
        new Dictionary<int, int>
        {
            [DestructionDefinitionCatalog.OrionXDefinitionId] = 800,
            [DestructionDefinitionCatalog.TransportAircraftDefinitionId] = 250,
        };

    /// <summary>The movement speed assumed for an unknown aircraft.</summary>
    private const int DefaultMovementSpeed = 120;

    /// <summary>Fixed-point divisor for vertical speed.</summary>
    private const int OriginalSpeedScale = 512;

    /// <summary>Number of movement steps a wreck falls per tick.</summary>
    private const int OriginalSpeedStepsPerTick = 3;

    private readonly GameMap _map;
    private readonly DamageResolver _damage;
    private readonly EffectFactory _effects;

    /// <summary>
    /// Creates a wreckage system for one map.
    /// </summary>
    /// <param name="map">The map being simulated.</param>
    /// <param name="damage">The resolver applying the blast.</param>
    public WreckageSystem(GameMap map, DamageResolver damage)
        : this(map, damage, new EffectFactory(map))
    {
    }

    /// <summary>Creates a wreckage system sharing the destruction effect factory of this tick.</summary>
    /// <param name="map">The map holding wrecks and blast targets.</param>
    /// <param name="damage">The resolver applying blast damage.</param>
    /// <param name="effects">The factory creating visible crash effects.</param>
    internal WreckageSystem(
        GameMap map,
        DamageResolver damage,
        EffectFactory effects)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentNullException.ThrowIfNull(effects);
        _map = map;
        _damage = damage;
        _effects = effects;
    }

    /// <summary>
    /// Sets off whatever one destroyed entity leaves behind.
    /// </summary>
    /// <param name="entity">The entity that was just destroyed.</param>
    /// <param name="wasAirborne">Whether an aircraft was still flying when it died.</param>
    /// <returns>Whether a blast went off.</returns>
    public bool Detonate(DamageableEntity entity, bool wasAirborne) =>
        Detonate(entity, wasAirborne, new CombatTickIndex(_map));

    /// <summary>
    /// Sets off one wreck while sharing the spatial index of the current combat tick.
    /// </summary>
    /// <param name="entity">The entity that was just destroyed.</param>
    /// <param name="wasAirborne">Whether an aircraft was still flying when it died.</param>
    /// <param name="index">The current combat tick index.</param>
    /// <returns>Whether a blast went off.</returns>
    internal bool Detonate(
        DamageableEntity entity,
        bool wasAirborne,
        CombatTickIndex index)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(index);
        if (entity is Aircraft aircraft)
        {
            bool isOrionX =
                aircraft.DefinitionId == DestructionDefinitionCatalog.OrionXDefinitionId;
            FallingAircraftWreckEntity wreck = AddFallingWreck(
                aircraft,
                appliesCrashDamage: wasAirborne || isOrionX,
                isOrionX);
            _map.RemoveEntity(aircraft);
            if (!wreck.HasLanded)
            {
                // The wreck is still in the air. Its blast, if it has one, belongs to the tick
                // it lands in, so nothing has gone off yet for this tick's callers to react to.
                return false;
            }

            ResolveAircraftImpact(wreck, index);
            return wreck.AppliesCrashDamage;
        }

        int weaponId = GetWreckageWeaponId(entity);
        if (weaponId < 0)
        {
            return false;
        }

        DetonateWeapon(
            entity.Position,
            entity.OwnerId,
            entity.Id,
            weaponId,
            index);
        return true;
    }

    /// <summary>
    /// Advances falling aircraft wrecks and detonates those reaching the ground.
    /// </summary>
    /// <param name="index">The current combat position index.</param>
    /// <returns>Whether at least one crash detonated.</returns>
    internal bool AdvanceTick(CombatTickIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        bool detonated = false;
        foreach (FallingAircraftWreckEntity wreck in _map.Entities
            .OfType<FallingAircraftWreckEntity>()
            .OrderBy(wreck => wreck.Id)
            .ToArray())
        {
            if (!wreck.IsInAftermath)
            {
                wreck.AdvanceTick(_map.WidthInPixels, _map.HeightInPixels);
                if (!wreck.HasLanded)
                {
                    continue;
                }

                ResolveAircraftImpact(wreck, index);
                detonated |= wreck.AppliesCrashDamage;
                continue;
            }

            if (wreck.AftermathTicksRemaining % AftermathExplosionIntervalTicks == 0)
            {
                AddAircraftEffects(wreck);
            }

            if (wreck.AftermathTicksRemaining == 0)
            {
                _map.RemoveEntity(wreck);
            }
            else
            {
                wreck.AdvanceAftermathTick();
            }
        }

        return detonated;
    }

    /// <summary>
    /// Applies one wreckage weapon at a fixed ground position.
    /// </summary>
    /// <param name="position">The blast centre.</param>
    /// <param name="ownerId">The player credited with the blast.</param>
    /// <param name="sourceEntityId">The source used for deterministic identity.</param>
    /// <param name="weaponId">The wreckage weapon identifier.</param>
    /// <param name="index">The current combat position index.</param>
    private void DetonateWeapon(
        FixedVector2 position,
        int ownerId,
        Guid sourceEntityId,
        int weaponId,
        CombatTickIndex index)
    {
        WeaponDefinition weapon = WeaponCatalog.Get(weaponId);
        int[] damage = Enum.GetValues<DamageClass>()
            .Select(damageClass => _map.CombatBalance.GetBaseDamage(weaponId, damageClass))
            .ToArray();
        var blast = new Projectile(
            position,
            ownerId,
            weapon.FlightSpriteId,
            weaponId,
            sourceEntityId,
            targetEntityId: Guid.Empty,
            position,
            damage);
        blast.RestorePersistentState(DeterministicEntityId.Derive(
            sourceEntityId,
            uint.MaxValue,
            DeterministicEntityId.ProjectileSalt));
        _map.AddEntity(blast);
        _map.RemoveEntity(blast);

        new SplashDamage(_map, _damage, index).ApplyWithSource(
            blast,
            weapon,
            new DamageSource(ownerId, null, DamageCause.Wreckage));
    }

    /// <summary>
    /// Adds a visible wreck that preserves the aircraft's current height and orientation.
    /// </summary>
    /// <param name="aircraft">The destroyed airborne aircraft.</param>
    private FallingAircraftWreckEntity AddFallingWreck(
        Aircraft aircraft,
        bool appliesCrashDamage,
        bool isOrionX)
    {
        var wreck = new FallingAircraftWreckEntity(
            aircraft.Position,
            aircraft.OwnerId,
            aircraft.SpriteId,
            aircraft.Id,
            aircraft.DefinitionId,
            aircraft.BodyAngle,
            CombatGeometry.ToPixels(aircraft.Height),
            appliesCrashDamage,
            isOrionX,
            GetFallSpeed(aircraft.DefinitionId),
            isOrionX ? FixedVector2.Zero : aircraft.Velocity)
        {
            AnimationIndex = aircraft.AnimationIndex,
            DirectionTableIndex = aircraft.DirectionTableIndex,
            Direction = aircraft.Direction,
            FrameIndex = aircraft.FrameIndex,
        };
        wreck.RestorePersistentState(DeterministicEntityId.Derive(
            aircraft.Id,
            uint.MaxValue,
            DeterministicEntityId.EffectSalt));
        wreck.RestoreRandomState(aircraft.RandomState);
        _map.AddEntity(wreck);
        return wreck;
    }

    /// <summary>Converts the definition speed into the crash's vertical tick speed.</summary>
    /// <param name="definitionId">The aircraft definition identifier.</param>
    /// <returns>The positive whole-pixel fall speed used by this simulation.</returns>
    private static int GetFallSpeed(int definitionId)
    {
        int movementSpeed = UnitDefinitionCatalog.TryGet(definitionId, out UnitDefinition? definition)
            ? definition.MovementSpeed
            : FallbackMovementSpeeds.TryGetValue(definitionId, out int fallbackSpeed)
                ? fallbackSpeed
                : DefaultMovementSpeed;

        // Scale vertical speed to the simulation clock.
        int originalVerticalSpeed = (movementSpeed >> 1) + (2 * movementSpeed);
        return Math.Max(
            1,
            ((originalVerticalSpeed * OriginalSpeedStepsPerTick) + OriginalSpeedScale - 1) /
                OriginalSpeedScale);
    }

    /// <summary>
    /// Gets the weapon one destroyed entity detonates with.
    /// </summary>
    /// <param name="entity">The destroyed entity.</param>
    /// <returns>Minus one when nothing goes off; otherwise the weapon identifier.</returns>
    private static int GetWreckageWeaponId(DamageableEntity entity)
    {
        if (entity is not MobileEntity unit ||
            !SupportModules.Has(unit, PrototypeSupportModules.Demolition) ||
            !SupportModules.TryGetConfiguration(unit, out Production.Prototypes.PrototypeConfiguration design))
        {
            return -1;
        }

        // Only the medium and large chassis carry a charge that goes off.
        return design.ChassisSize switch
        {
            Production.Prototypes.PrototypeChassisSize.Medium =>
                WeaponCatalog.SmallDemolitionWeaponId,
            Production.Prototypes.PrototypeChassisSize.Large =>
                WeaponCatalog.LargeDemolitionWeaponId,
            _ => -1,
        };
    }

    /// <summary>Applies optional crash damage and starts the six-event visible aftermath.</summary>
    /// <param name="wreck">The newly landed wreck.</param>
    /// <param name="index">The current position index.</param>
    private void ResolveAircraftImpact(FallingAircraftWreckEntity wreck, CombatTickIndex index)
    {
        if (wreck.AppliesCrashDamage)
        {
            DetonateWeapon(
                wreck.Position,
                wreck.OwnerId,
                wreck.SourceEntityId,
                WeaponCatalog.AircraftCrashWeaponId,
                index);
        }

        AddAircraftEffects(wreck);
        wreck.BeginAftermath();
    }

    /// <summary>Creates one size-dependent explosion and debris pair for an aircraft.</summary>
    /// <param name="wreck">The wreck owning the deterministic random stream.</param>
    private void AddAircraftEffects(FallingAircraftWreckEntity wreck)
    {
        int sizeClass = CombatDefinitionCatalog.Get(wreck.DefinitionId).SizeClass;
        _effects.AddAircraftEffects(wreck, sizeClass);
    }
}
