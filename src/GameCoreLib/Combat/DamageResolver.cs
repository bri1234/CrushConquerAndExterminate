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

using GameCoreLib.Buildings;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.Production;

namespace GameCoreLib.Combat;

/// <summary>
/// Applies damage to a target and removes it when it runs out of hit points.
/// </summary>
public sealed class DamageResolver
{
    private readonly GameMap _map;
    private readonly BuildingSystem _buildings;
    private readonly IReadOnlyDictionary<int, PlayerProductionState>? _players;
    private readonly MultiplayerMatchState? _match;
    private readonly Action<DamageableEntity>? _onDestroyed;
    private readonly SimulationEventReporter? _events;
    private readonly List<DestroyedEntity> _destroyed = [];

    /// <summary>
    /// Describes one entity that damage destroyed during this tick.
    /// </summary>
    /// <param name="Entity">The destroyed entity.</param>
    /// <param name="WasAirborne">Whether an aircraft was still flying when it died.</param>
    public readonly record struct DestroyedEntity(DamageableEntity Entity, bool WasAirborne);

    /// <summary>
    /// Creates a damage resolver for one map.
    /// </summary>
    /// <param name="map">The map holding the targets.</param>
    /// <param name="players">
    /// The players whose score table records kills and losses, or <see langword="null"/> when
    /// the caller is not running a match.
    /// </param>
    /// <param name="match">The optional current team relationships.</param>
    /// <param name="onDestroyed">The optional synchronous notification of a damage-confirmed death.</param>
    public DamageResolver(
        GameMap map,
        IReadOnlyDictionary<int, PlayerProductionState>? players = null,
        MultiplayerMatchState? match = null,
        Action<DamageableEntity>? onDestroyed = null)
        : this(map, players, match, onDestroyed, events: null)
    {
    }

    /// <summary>
    /// Creates a damage resolver that also reports damage and deaths to a diagnostic sink.
    /// </summary>
    /// <param name="map">The map holding the targets.</param>
    /// <param name="players">The players whose score table records kills and losses.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <param name="onDestroyed">The optional synchronous notification of a damage-confirmed death.</param>
    /// <param name="events">The optional reporter of transient simulation events.</param>
    internal DamageResolver(
        GameMap map,
        IReadOnlyDictionary<int, PlayerProductionState>? players,
        MultiplayerMatchState? match,
        Action<DamageableEntity>? onDestroyed,
        SimulationEventReporter? events)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _players = players;
        _match = match;
        _onDestroyed = onDestroyed;
        _events = events;
        _buildings = new BuildingSystem(map);
    }

    /// <summary>
    /// Estimates damage from a whole-percentage armour value for planning callers.
    /// </summary>
    /// <param name="rawDamage">The non-negative damage before armour.</param>
    /// <param name="armorPercent">The target's total damage reduction in percent.</param>
    /// <returns>The damage that reaches the hit points.</returns>
    public static int GetEffectiveDamage(int rawDamage, int armorPercent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rawDamage);
        int armor = Math.Clamp(armorPercent, 0, VeterancyTables.MaximumArmorPercent);
        return rawDamage - (int)((long)rawDamage * armor / 100);
    }

    /// <summary>Calculates damage using the default armour fraction, including immunity.</summary>
    internal static int GetDamageAfterArmor(int rawDamage, int armor)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rawDamage);
        ArgumentOutOfRangeException.ThrowIfNegative(armor);
        return (int)Math.Max(0, rawDamage - (long)rawDamage * armor / VeterancyTables.FractionScale);
    }

    /// <summary>
    /// Gets the damage reduction one definition and armor upgrade provide, in percent.
    /// </summary>
    /// <remarks>
    /// This is the planning counterpart of the entity overload: it answers what a unit *would*
    /// withstand if it were produced now. The temporary bonus a living entity may carry is not
    /// part of it, because it belongs to a situation rather than to a definition.
    /// </remarks>
    /// <param name="balance">The armour and damage values of the match.</param>
    /// <param name="definitionId">The stable unit- or building-definition identifier.</param>
    /// <param name="prototypeConfigurationWord">The modular configuration word, or zero.</param>
    /// <param name="armorUpgradeLevel">The armor upgrade the unit was produced with.</param>
    /// <returns>The reduction from zero through one hundred.</returns>
    public static int GetArmorPercent(
        CombatBalance balance,
        int definitionId,
        int prototypeConfigurationWord,
        int armorUpgradeLevel)
    {
        ArgumentNullException.ThrowIfNull(balance);
        int baseArmor = CombatLoadoutResolver.TryResolve(
            definitionId,
            prototypeConfigurationWord,
            out CombatDefinition? definition)
            ? balance.GetBaseArmor(definition.DefinitionId)
            : 0;
        return Math.Min(
            VeterancyTables.MaximumArmorPercent,
            VeterancyTables.ToPercent(baseArmor + VeterancyTables.GetArmorBonus(armorUpgradeLevel)));
    }

    /// <summary>
    /// Gets the total damage reduction one target benefits from, in percent.
    /// </summary>
    /// <param name="balance">The armour and damage values of the match.</param>
    /// <param name="target">The entity being hit.</param>
    /// <param name="definition">The target's combat definition.</param>
    /// <returns>The reduction from zero through one hundred.</returns>
    public static int GetArmorPercent(CombatBalance balance, GameEntity target, CombatDefinition definition)
        => Math.Min(
            VeterancyTables.MaximumArmorPercent,
            VeterancyTables.ToPercent(GetArmor(balance, target, definition)));

    /// <summary>Gets the additive default armour fraction of a live target.</summary>
    /// <param name="balance">The armour and damage values of the match.</param>
    /// <param name="target">The entity being hit.</param>
    /// <param name="definition">The target's combat definition; a prototype carries its chassis identifier.</param>
    /// <returns>The base armour plus the upgrade and the temporary bonus.</returns>
    internal static int GetArmor(CombatBalance balance, GameEntity target, CombatDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(definition);

        int upgradeLevel = target is MobileEntity unit ? unit.ArmorUpgradeLevel : 0;
        int temporaryBonus = target is DamageableEntity damageable
            ? damageable.TemporaryArmorBonus
            : 0;
        return balance.GetBaseArmor(definition.DefinitionId) +
            VeterancyTables.GetArmorBonus(upgradeLevel) +
            temporaryBonus;
    }

    /// <summary>
    /// Applies one hit to a target, destroying it when its hit points reach zero.
    /// </summary>
    /// <param name="target">The entity that was hit.</param>
    /// <param name="rawDamage">The class damage of the shot before armour.</param>
    /// <param name="attacker">The entity that fired, when it is still around.</param>
    /// <param name="wasCrushed">Whether the target was run over rather than shot.</param>
    /// <returns>The hit points actually removed.</returns>
    public int Apply(
        DamageableEntity target,
        int rawDamage,
        DamageableEntity? attacker = null,
        bool wasCrushed = false) =>
        Apply(
            target,
            rawDamage,
            attacker is null
                ? null
                : new DamageSource(attacker.OwnerId, attacker, DamageCause.Weapon),
            wasCrushed);

    /// <summary>
    /// Applies damage whose owning player may outlive the attacking entity.
    /// </summary>
    /// <param name="target">The entity that was hit.</param>
    /// <param name="rawDamage">The class damage before armour.</param>
    /// <param name="source">The source used for experience and statistics.</param>
    /// <param name="wasCrushed">Whether the target was run over.</param>
    /// <param name="ignoresArmor">Whether the raw damage bypasses all armour.</param>
    /// <returns>The hit points actually removed.</returns>
    internal int Apply(
        DamageableEntity target,
        int rawDamage,
        DamageSource? source,
        bool wasCrushed = false,
        bool ignoresArmor = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegative(rawDamage);

        // A target that died earlier in this tick absorbs nothing more.
        if (target.IsDestroyed || !AttackEvaluator.IsAttackable(target, out CombatDefinition definition))
        {
            return 0;
        }

        int damage = ignoresArmor
            ? rawDamage
            : GetDamageAfterArmor(rawDamage, GetArmor(_map.CombatBalance, target, definition));
        if (damage == 0)
        {
            return 0;
        }

        int applied;
        if (target is StructureEntity structure)
        {
            // Structures need their lifecycle honoured: the building system enters the
            // destroying state, releases the oil source, and rebuilds wall connections. The
            // visible sequence is started from the destroyed list like every other entity's.
            StructureDamageState previousDamageState = structure.DamageState;
            applied = _buildings.ApplyDamage(structure.Id, damage, GetDeathCause(source));
            AddDamageTransitionExplosions(structure, previousDamageState);
        }
        else
        {
            applied = target.ApplyDamage(damage);
        }

        if (applied > 0)
        {
            _events?.Damage(target, applied, source);
        }

        if (source?.Attacker is DamageableEntity attacker &&
            (target is not StructureEntity || definition.IsShootThrough))
        {
            // Experience includes damage beyond the target's remaining hit points.
            Veterancy.CreditDamage(attacker, target, damage);
        }

        if (target.IsDestroyed)
        {
            _onDestroyed?.Invoke(target);
            _events?.Destroyed(target, GetDeathCause(source), source);
            target.BeginDestruction(GetDeathCause(source));
            RecordDestruction(target, definition, source, wasCrushed);
            _destroyed.Add(new DestroyedEntity(
                target,
                target is Aircraft { IsAirborne: true }));
            DestroyPassengers(target, source);
        }

        return applied;
    }

    /// <summary>Recursively kills every unit carried by a destroyed container.</summary>
    /// <param name="container">The entity whose passengers are being released by death.</param>
    /// <param name="source">The damage owner receiving passenger kill credit.</param>
    /// <remarks>
    /// This runs for every death, so the common case of a container with nobody inside walks
    /// the entity list once and allocates nothing. Only a transport can carry a unit, which
    /// skips the walk entirely for a structure, a tower, or a wall.
    /// </remarks>
    private void DestroyPassengers(DamageableEntity container, DamageSource? source)
    {
        if (container is not MobileEntity)
        {
            return;
        }

        List<MobileEntity>? passengers = null;
        foreach (GameEntity entity in _map.Entities)
        {
            if (entity is MobileEntity { IsDestroyed: false } unit &&
                unit.ContainerEntityId == container.Id)
            {
                (passengers ??= []).Add(unit);
            }
        }

        if (passengers is null)
        {
            return;
        }

        passengers.Sort((first, second) => first.Id.CompareTo(second.Id));
        foreach (MobileEntity passenger in passengers)
        {
            passenger.SetContainerEntityId(null);
            Apply(
                passenger,
                passenger.HitPoints,
                source,
                ignoresArmor: true);
        }
    }

    /// <summary>Throws up small blasts when a hit drops a structure into a worse damage band.</summary>
    /// <param name="structure">The structure that was hit.</param>
    /// <param name="previousDamageState">The band the structure was in before the hit.</param>
    /// <remarks>
    /// Only a finished structure reacts. A construction site and a structure being recycled both
    /// move through the same hit-point bands without being damaged, and a destroyed one has left
    /// the operational state for its destruction sequence, which brings its own effects.
    /// </remarks>
    private void AddDamageTransitionExplosions(
        StructureEntity structure,
        StructureDamageState previousDamageState)
    {
        if (structure.State != StructureState.Operational ||
            structure.DamageState <= previousDamageState)
        {
            return;
        }

        new EffectFactory(_map).AddDamageTransitionExplosions(structure);
    }

    /// <summary>Selects the visual death cause from the damage source.</summary>
    private static EntityDeathCause GetDeathCause(DamageSource? source)
    {
        if (source is not DamageSource damageSource)
        {
            return EntityDeathCause.Normal;
        }

        if (damageSource.Cause == DamageCause.Crushing)
        {
            return EntityDeathCause.Crushing;
        }

        return damageSource.WeaponFlags.HasFlag(WeaponFlags.FlameWeapon)
            ? EntityDeathCause.Burning
            : EntityDeathCause.Normal;
    }

    /// <summary>
    /// Hands over the entities destroyed since the last call and clears the list.
    /// </summary>
    /// <returns>The destroyed entities in the order they died.</returns>
    /// <remarks>
    /// Wreckage is collected rather than detonated on the spot, because one blast can destroy
    /// something that explodes in turn; working through a list keeps that chain from recursing
    /// into the middle of an unfinished blast.
    /// </remarks>
    public DestroyedEntity[] TakeDestroyed()
    {
        DestroyedEntity[] destroyed = [.. _destroyed];
        _destroyed.Clear();
        return destroyed;
    }

    /// <summary>
    /// Writes one destroyed entity into the score table of both sides.
    /// </summary>
    /// <param name="target">The destroyed entity.</param>
    /// <param name="definition">The target's combat definition.</param>
    /// <param name="source">The owner and optional entity that destroyed it.</param>
    /// <param name="wasCrushed">Whether the target was run over rather than shot.</param>
    private void RecordDestruction(
        DamageableEntity target,
        CombatDefinition definition,
        DamageSource? source,
        bool wasCrushed)
    {
        // Scenery and other objects nobody paid for never appear in the score.
        if (_players is null || definition.ExcludedFromStatistics ||
            source is not DamageSource damageSource ||
            target.OwnerId is < 1 or > 8 || damageSource.OwnerId is < 1 or > 8 ||
            !_players.TryGetValue(target.OwnerId, out PlayerProductionState? victim) ||
            !_players.TryGetValue(damageSource.OwnerId, out PlayerProductionState? scorer))
        {
            return;
        }

        victim.RecordLoss(wasCrushed);
        scorer.RecordKill(damageSource.OwnerId == target.OwnerId);
    }

    /// <summary>
    /// Gets whether two owners are the same player or current allies.
    /// </summary>
    /// <param name="firstOwnerId">The first entity owner.</param>
    /// <param name="secondOwnerId">The second entity owner.</param>
    /// <returns>Whether damage treats the owners as allied.</returns>
    internal bool AreAllied(int firstOwnerId, int secondOwnerId) =>
        _match?.AreAllied(firstOwnerId, secondOwnerId) ??
        firstOwnerId > 0 && firstOwnerId == secondOwnerId;

    /// <summary>Gets the optional current team relationships.</summary>
    internal MultiplayerMatchState? Match => _match;
}
