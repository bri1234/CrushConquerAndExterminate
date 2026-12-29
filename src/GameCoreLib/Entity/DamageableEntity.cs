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

namespace GameCoreLib.Entity;

/// <summary>
/// Provides hit-point state and damage behavior for a damageable game entity.
/// </summary>
public abstract class DamageableEntity : GameEntity
{
    private int[] _destructionEventTicks = [];

    /// <summary>
    /// Gets the maximum number of hit points.
    /// </summary>
    public int MaximumHitPoints
    {
        get;
    }

    /// <summary>
    /// Gets the current number of hit points.
    /// </summary>
    public int HitPoints
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the entity has no hit points remaining.
    /// </summary>
    public bool IsDestroyed => HitPoints == 0;

    /// <summary>Gets the current deterministic destruction stage.</summary>
    public DestructionPhase DestructionPhase
    {
        get; private set;
    }

    /// <summary>Gets the cause that selected the current destruction path.</summary>
    public EntityDeathCause DeathCause
    {
        get; private set;
    }

    /// <summary>Gets the ticks completed in the current destruction stage.</summary>
    public int DestructionElapsedTicks
    {
        get; private set;
    }

    /// <summary>Gets the stage-specific event counter.</summary>
    public int DestructionStep
    {
        get; private set;
    }

    /// <summary>Gets the next deterministic child-effect sequence number.</summary>
    public uint EffectSequence
    {
        get; private set;
    }

    /// <summary>Gets the direct sound selected for this death, or minus one.</summary>
    public int DestructionSoundId { get; private set; } = -1;

    /// <summary>Gets the scheduled structure-destruction event ticks.</summary>
    public IReadOnlyList<int> DestructionEventTicks => _destructionEventTicks;

    /// <summary>
    /// Gets the number of simulation ticks before the entity may fire again.
    /// </summary>
    public int AttackCooldownTicks
    {
        get => Combat.CombatTiming.ToSimulationTicks(AttackCooldownSteps);
        internal set => AttackCooldownSteps = Combat.CombatTiming.FromSimulationTicks(value);
    }

    /// <summary>Gets the remaining primary cooldown duration in 30-Hz steps.</summary>
    public int AttackCooldownSteps
    {
        get; internal set;
    }

    /// <summary>
    /// Gets how many shots of the current volley have already been fired.
    /// </summary>
    /// <remarks>
    /// A volley fires its shots at the short fire delay and is followed by the much longer
    /// reload, which is what gives weapons like the machine gun their burst rhythm.
    /// </remarks>
    public int VolleyShotIndex
    {
        get; internal set;
    }

    /// <summary>Gets the remaining cooldown of the optional secondary attack channel.</summary>
    public int SecondaryAttackCooldownTicks
    {
        get => Combat.CombatTiming.ToSimulationTicks(SecondaryAttackCooldownSteps);
        internal set => SecondaryAttackCooldownSteps = Combat.CombatTiming.FromSimulationTicks(value);
    }

    /// <summary>Gets the remaining secondary cooldown duration in 30-Hz steps.</summary>
    public int SecondaryAttackCooldownSteps
    {
        get; internal set;
    }

    /// <summary>Gets the number of shots fired in the secondary channel's current volley.</summary>
    public int SecondaryVolleyShotIndex
    {
        get; internal set;
    }

    /// <summary>
    /// Gets which muzzle group of the primary channel fires the next shot.
    /// </summary>
    /// <remarks>
    /// A weapon whose firing animation carries muzzles on several frames leaves from a
    /// different tube on every shot. The counter selects that tube and keeps growing, so the
    /// choice does not restart with every volley.
    /// </remarks>
    public int MuzzleGroupIndex
    {
        get; internal set;
    }

    /// <summary>Gets which muzzle group of the secondary channel fires the next shot.</summary>
    public int SecondaryMuzzleGroupIndex
    {
        get; internal set;
    }

    /// <summary>
    /// Gets how many simulation ticks the entity still counts as firing.
    /// </summary>
    public int FiringTicks
    {
        get => Combat.CombatTiming.ToSimulationTicks(FiringSteps);
        internal set => FiringSteps = Combat.CombatTiming.FromSimulationTicks(value);
    }

    /// <summary>Gets the remaining firing duration in 30-Hz steps.</summary>
    public int FiringSteps
    {
        get; internal set;
    }

    /// <summary>Gets the rational combat-clock remainder, less than the simulation frequency.</summary>
    public int CombatStepRemainder
    {
        get; internal set;
    }

    /// <summary>Gets the initial aim selecting the retained firing animation clock.</summary>
    public byte FiringStartAngle
    {
        get; internal set;
    }

    /// <summary>Gets whether the entity is showing its firing animation.</summary>
    public bool IsFiring => FiringTicks > 0;

    /// <summary>
    /// Gets how many shots the entity has fired in total.
    /// </summary>
    /// <remarks>
    /// The counter makes every projectile identifier reproducible, so that all peers of a
    /// lockstep match agree on it.
    /// </remarks>
    public uint ShotSequence
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the total damage this entity has dealt to enemies.
    /// </summary>
    /// <remarks>
    /// Experience is counted in damage after armour, including overkill, so a weapon that
    /// bounces off a target earns nothing for trying.
    /// </remarks>
    public int Experience
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the veteran rank from zero through two.
    /// </summary>
    /// <remarks>
    /// The thresholds are the entity's own maximum hit points and twice that, so a fragile
    /// unit is promoted sooner than a tough one for the same work.
    /// </remarks>
    public int VeteranRank
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the fractional hit points a regenerating entity has accumulated.
    /// </summary>
    public int RegenerationAccumulator
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the temporary damage bonus in 256ths, rebuilt once per simulation tick.
    /// </summary>
    /// <remarks>
    /// Only the Ashborn berserker assembly of a modular vehicle raises it. It is derived
    /// state: every tick clears it and the aura pass fills it in again, so it is neither
    /// saved nor sent.
    /// </remarks>
    public int TemporaryAttackBonus
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the temporary damage reduction in 256ths, rebuilt once per simulation tick.
    /// </summary>
    /// <remarks>
    /// The armour module of a modular vehicle and the Mechanoids shield assembly both add to
    /// it. Like <see cref="TemporaryAttackBonus"/> it is derived state.
    /// </remarks>
    public int TemporaryArmorBonus
    {
        get; internal set;
    }

    /// <summary>
    /// Gets whether this entity is currently hidden from the minimap of other players.
    /// </summary>
    public bool IsHiddenFromEnemyMinimap
    {
        get; internal set;
    }

    /// <summary>
    /// Initializes the damageable entity with full hit points.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="maximumHitPoints">The positive maximum number of hit points.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    protected DamageableEntity(FixedVector2 position, int maximumHitPoints, int ownerId, int spriteId)
        : base(position, ownerId, spriteId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumHitPoints);

        MaximumHitPoints = maximumHitPoints;
        HitPoints = maximumHitPoints;
    }

    /// <summary>
    /// Reduces the hit points without allowing them to fall below zero.
    /// </summary>
    /// <param name="damage">The non-negative amount of damage to apply.</param>
    /// <returns>The number of hit points actually removed.</returns>
    public int ApplyDamage(int damage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);

        int appliedDamage = Math.Min(damage, HitPoints);
        HitPoints -= appliedDamage;
        return appliedDamage;
    }

    /// <summary>
    /// Starts a destruction sequence after hit points reached zero.
    /// </summary>
    /// <param name="cause">The visual death cause.</param>
    internal void BeginDestruction(EntityDeathCause cause)
    {
        if (!IsDestroyed)
        {
            throw new InvalidOperationException("Only an entity with zero hit points can be destroyed.");
        }

        if (DestructionPhase != DestructionPhase.None)
        {
            return;
        }

        DeathCause = cause;
        EnterDestructionPhase(DestructionPhase.Pending);
    }

    /// <summary>Enters a new destruction stage and resets its local clock and step.</summary>
    /// <param name="phase">The stage to enter.</param>
    internal void EnterDestructionPhase(DestructionPhase phase)
    {
        if (!Enum.IsDefined(phase) || phase == DestructionPhase.None)
        {
            throw new ArgumentOutOfRangeException(nameof(phase));
        }

        DestructionPhase = phase;
        DestructionElapsedTicks = 0;
        DestructionStep = 0;
    }

    /// <summary>Advances the local destruction clock by one simulation tick.</summary>
    internal void AdvanceDestructionTick() => DestructionElapsedTicks++;

    /// <summary>Advances the stage-specific destruction event counter.</summary>
    internal void AdvanceDestructionStep() => DestructionStep++;

    /// <summary>Reserves and returns the next child-effect sequence number.</summary>
    /// <returns>The sequence number unique within this destruction.</returns>
    internal uint NextEffectSequence() => EffectSequence++;

    /// <summary>Stores the direct sound selected at destruction initialization.</summary>
    /// <param name="soundId">The SOUN slot, or minus one.</param>
    internal void SetDestructionSoundId(int soundId)
    {
        if (soundId < -1)
        {
            throw new ArgumentOutOfRangeException(nameof(soundId));
        }

        DestructionSoundId = soundId;
    }

    /// <summary>Stores the eight absolute event ticks of a large building destruction.</summary>
    /// <param name="eventTicks">The event ticks from zero through thirty-one.</param>
    internal void SetDestructionEventTicks(IEnumerable<int> eventTicks)
    {
        ArgumentNullException.ThrowIfNull(eventTicks);
        int[] ticks = eventTicks.ToArray();
        if (ticks.Length != 8 || ticks.Any(tick => tick is < 0 or > 31))
        {
            throw new ArgumentException(
                "A large building destruction needs eight event ticks from zero through thirty-one.",
                nameof(eventTicks));
        }

        _destructionEventTicks = ticks;
    }

    /// <summary>Restores a persisted destruction sequence.</summary>
    /// <param name="phase">The persisted stage.</param>
    /// <param name="cause">The persisted death cause.</param>
    /// <param name="elapsedTicks">The non-negative stage clock.</param>
    /// <param name="step">The non-negative event counter.</param>
    /// <param name="effectSequence">The next child-effect sequence number.</param>
    /// <param name="soundId">The selected sound, or minus one.</param>
    /// <param name="eventTicks">The optional building event schedule.</param>
    internal void RestoreDestructionState(
        DestructionPhase phase,
        EntityDeathCause cause,
        int elapsedTicks,
        int step,
        uint effectSequence,
        int soundId,
        IEnumerable<int>? eventTicks)
    {
        if (!Enum.IsDefined(phase))
        {
            throw new ArgumentOutOfRangeException(nameof(phase));
        }

        if (!Enum.IsDefined(cause))
        {
            throw new ArgumentOutOfRangeException(nameof(cause));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(elapsedTicks);
        ArgumentOutOfRangeException.ThrowIfNegative(step);
        if (soundId < -1)
        {
            throw new ArgumentOutOfRangeException(nameof(soundId));
        }

        int[] restoredEventTicks = eventTicks?.ToArray() ?? [];
        if (restoredEventTicks.Length is not 0 and not 8 ||
            restoredEventTicks.Any(tick => tick is < 0 or > 31))
        {
            throw new ArgumentException("The destruction event schedule is invalid.", nameof(eventTicks));
        }

        DestructionPhase = phase;
        DeathCause = cause;
        DestructionElapsedTicks = elapsedTicks;
        DestructionStep = step;
        EffectSequence = effectSequence;
        DestructionSoundId = soundId;
        _destructionEventTicks = restoredEventTicks;
    }

    /// <summary>
    /// Restores hit points without exceeding the maximum.
    /// </summary>
    /// <param name="hitPoints">The non-negative number of hit points to restore.</param>
    /// <returns>The number of hit points actually restored.</returns>
    public int RestoreHitPoints(int hitPoints)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hitPoints);

        int restoredHitPoints = Math.Min(hitPoints, MaximumHitPoints - HitPoints);
        HitPoints += restoredHitPoints;
        return restoredHitPoints;
    }

    /// <summary>
    /// Restores the damage state read from a persisted level.
    /// </summary>
    /// <param name="hitPoints">The persisted current hit points.</param>
    internal void RestoreDamageState(int hitPoints)
    {
        if ((uint)hitPoints > (uint)MaximumHitPoints)
        {
            throw new ArgumentOutOfRangeException(
                nameof(hitPoints),
                hitPoints,
                $"The hit points must be between 0 and {MaximumHitPoints}.");
        }

        HitPoints = hitPoints;
    }

    /// <summary>
    /// Restores the firing state read from a persisted level.
    /// </summary>
    /// <param name="attackCooldownSteps">The non-negative remaining cooldown in 30 Hz steps.</param>
    /// <param name="volleyShotIndex">The non-negative number of shots already fired in the volley.</param>
    /// <param name="shotSequence">The total number of shots fired.</param>
    /// <param name="experience">The non-negative damage dealt to enemies so far.</param>
    /// <param name="veteranRank">The veteran rank from zero through two.</param>
    /// <param name="regenerationAccumulator">The non-negative fractional healing carried over.</param>
    /// <param name="secondaryAttackCooldownSteps">The secondary channel's non-negative cooldown in 30 Hz steps.</param>
    /// <param name="secondaryVolleyShotIndex">The secondary channel's non-negative volley position.</param>
    /// <param name="muzzleGroupIndex">The primary channel's non-negative muzzle group position.</param>
    /// <param name="secondaryMuzzleGroupIndex">The secondary channel's non-negative muzzle group position.</param>
    /// <param name="firingSteps">The non-negative remaining firing time in 30 Hz steps.</param>
    /// <param name="firingStartAngle">The initial aim selecting the firing animation clock.</param>
    /// <param name="combatStepRemainder">The combat clock fraction carried into the next simulation tick.</param>
    internal void RestoreCombatState(
        int attackCooldownSteps,
        int volleyShotIndex,
        uint shotSequence,
        int experience = 0,
        int veteranRank = 0,
        int regenerationAccumulator = 0,
        int secondaryAttackCooldownSteps = 0,
        int secondaryVolleyShotIndex = 0,
        int muzzleGroupIndex = 0,
        int secondaryMuzzleGroupIndex = 0,
        int firingSteps = 0,
        byte firingStartAngle = 0,
        int combatStepRemainder = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(attackCooldownSteps);
        ArgumentOutOfRangeException.ThrowIfNegative(volleyShotIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(experience);
        ArgumentOutOfRangeException.ThrowIfNegative(regenerationAccumulator);
        ArgumentOutOfRangeException.ThrowIfNegative(secondaryAttackCooldownSteps);
        ArgumentOutOfRangeException.ThrowIfNegative(secondaryVolleyShotIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(muzzleGroupIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(secondaryMuzzleGroupIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(firingSteps);
        if ((uint)veteranRank > Combat.VeterancyTables.MaximumRank)
        {
            throw new ArgumentOutOfRangeException(nameof(veteranRank));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(combatStepRemainder);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(combatStepRemainder, GameRules.TicksPerSecond);
        AttackCooldownSteps = attackCooldownSteps;
        VolleyShotIndex = volleyShotIndex;
        ShotSequence = shotSequence;
        Experience = experience;
        VeteranRank = veteranRank;
        RegenerationAccumulator = regenerationAccumulator;
        SecondaryAttackCooldownSteps = secondaryAttackCooldownSteps;
        SecondaryVolleyShotIndex = secondaryVolleyShotIndex;
        MuzzleGroupIndex = muzzleGroupIndex;
        SecondaryMuzzleGroupIndex = secondaryMuzzleGroupIndex;
        FiringSteps = firingSteps;
        FiringStartAngle = firingStartAngle;
        CombatStepRemainder = combatStepRemainder;
    }
}
