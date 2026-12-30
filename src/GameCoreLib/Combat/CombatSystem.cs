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

using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using GameCoreLib.Combat.Destruction;

namespace GameCoreLib.Combat;

/// <summary>
/// Drives one simulation tick of combat: shots in flight, then everything that can fire.
/// </summary>
/// <remarks>
/// The system runs after movement so that range and sight see the final positions of the
/// tick, and before production so that a building destroyed now no longer completes an order.
/// </remarks>
public sealed class CombatSystem
{
    private readonly GameMap _map;
    private readonly ProjectileSystem _projectiles;
    private readonly DamageResolver _damage;
    private readonly DestructionSystem _destruction;
    private readonly CrushSystem _crush;
    private readonly FenceArcSystem _fenceArcs;
    private readonly MultiplayerMatchState? _match;
    private readonly CombatTargetResolver _targets;
    private readonly SelfDestructSystem _selfDestruct;
    private readonly WeaponFireSystem _weapons;

    /// <summary>
    /// Creates a combat system for one map state.
    /// </summary>
    /// <param name="map">The map being simulated.</param>
    /// <param name="players">
    /// The players whose score table records kills and losses, or <see langword="null"/> when
    /// the caller is not running a match.
    /// </param>
    /// <param name="match">The optional current team relationships.</param>
    /// <param name="fogOfWar">The optional current visibility state.</param>
    /// <param name="onDestroyed">The optional synchronous notification used to retain witnessed deaths.</param>
    public CombatSystem(
        GameMap map,
        IReadOnlyDictionary<int, PlayerProductionState>? players = null,
        MultiplayerMatchState? match = null,
        FogOfWarState? fogOfWar = null,
        Action<DamageableEntity>? onDestroyed = null)
        : this(map, players, match, fogOfWar, onDestroyed, events: null)
    {
    }

    /// <summary>
    /// Creates a combat system that also reports damage and deaths to a diagnostic sink.
    /// </summary>
    /// <param name="map">The map being simulated.</param>
    /// <param name="players">The players whose score table records kills and losses.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <param name="fogOfWar">The optional current visibility state.</param>
    /// <param name="onDestroyed">The optional synchronous notification used to retain witnessed deaths.</param>
    /// <param name="events">The optional reporter of transient simulation events.</param>
    internal CombatSystem(
        GameMap map,
        IReadOnlyDictionary<int, PlayerProductionState>? players,
        MultiplayerMatchState? match,
        FogOfWarState? fogOfWar,
        Action<DamageableEntity>? onDestroyed,
        SimulationEventReporter? events)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _match = match;
        _targets = new CombatTargetResolver(map, match, fogOfWar);
        _damage = new DamageResolver(map, players, match, onDestroyed, events);
        _projectiles = new ProjectileSystem(map, _damage);
        _selfDestruct = new SelfDestructSystem(map, _projectiles, _damage);
        _weapons = new WeaponFireSystem(map, _projectiles, new CombatEffectFactory(map), _selfDestruct);
        _destruction = new DestructionSystem(map, _damage);
        _crush = new CrushSystem(map, _damage);
        _fenceArcs = new FenceArcSystem(map, _damage);
    }

    /// <summary>
    /// Advances every shot in flight and lets every ready attacker fire.
    /// </summary>
    public void AdvanceTick()
    {
        AdvanceCombatEffects();
        _crush.AdvanceTick();

        // Crushing can move an evading infantry unit, so build the position index afterwards.
        var index = new CombatTickIndex(_map);
        if (_destruction.AdvanceTick(index))
        {
            // A crash can remove walls and targets before attacks are evaluated.
            index = new CombatTickIndex(_map);
        }

        var evaluator = new AttackEvaluator(new LineOfSight(_map, index), _match);
        var acquisition = new TargetAcquisition(_map, evaluator, index, _targets.IsVisibleTo);
        _projectiles.AdvanceTick(index);

        // The energy fences damage without firing, so they run outside the attacker loop; what
        // their arcs destroy is still picked up by the wreckage pass at the end of the tick.
        _fenceArcs.AdvanceTick(index);

        foreach (DamageableEntity attacker in _map.Entities
            .OfType<DamageableEntity>()
            .Where(entity => entity is not MobileEntity { IsLoaded: true })
            .OrderBy(entity => entity.Id)
            .ToArray())
        {
            AdvanceAttacker(attacker, evaluator, acquisition, index);
            Veterancy.Regenerate(attacker);
        }

        DetonateWreckage(index);
    }

    /// <summary>
    /// Sets off what everything destroyed this tick was carrying, chains included.
    /// </summary>
    /// <remarks>
    /// A blast can destroy something that explodes in turn. The loop keeps working through the
    /// newly destroyed until nothing is left, with a limit so a pathological chain cannot hang
    /// the simulation.
    /// </remarks>
    private void DetonateWreckage(CombatTickIndex index)
    {
        const int maximumChainLength = 64;
        for (int round = 0; round < maximumChainLength; round++)
        {
            DamageResolver.DestroyedEntity[] destroyed = _damage.TakeDestroyed();
            if (destroyed.Length == 0)
            {
                return;
            }

            foreach (DamageResolver.DestroyedEntity wreck in destroyed)
            {
                _destruction.InitializeDestroyed(wreck.Entity, index);
            }
        }
    }

    /// <summary>
    /// Fades every standing beam bolt and removes the ones that are done.
    /// </summary>
    private void AdvanceCombatEffects()
    {
        foreach (BeamEffectEntity beam in _map.Entities.OfType<BeamEffectEntity>().ToArray())
        {
            beam.AdvanceTick();
            if (beam.IsComplete)
            {
                _map.RemoveEntity(beam);
            }
        }

        foreach (WaveEffectEntity wave in _map.Entities.OfType<WaveEffectEntity>().ToArray())
        {
            wave.AdvanceTick();
            if (wave.IsComplete)
            {
                _map.RemoveEntity(wave);
            }
        }
    }

    /// <summary>
    /// Advances the firing cycle of one entity.
    /// </summary>
    /// <param name="attacker">The entity that may be able to fire.</param>
    /// <param name="evaluator">The current attack evaluator.</param>
    /// <param name="acquisition">The current target search.</param>
    /// <param name="index">The current spatial index.</param>
    private void AdvanceAttacker(
        DamageableEntity attacker,
        AttackEvaluator evaluator,
        TargetAcquisition acquisition,
        CombatTickIndex index)
    {
        if (attacker.IsDestroyed || attacker is MobileEntity { IsDormant: true })
        {
            return;
        }

        if (attacker is MobileEntity { IsPreparingSuicide: true } suicide)
        {
            _selfDestruct.AdvanceSuicidePreparation(suicide, index);
            return;
        }

        if (!CombatArmamentResolver.TryGetArmaments(
                attacker,
                out CombatDefinition? definition,
                out IReadOnlyList<WeaponDefinition>? weapons))
        {
            TrackVehicleBody(attacker);
            return;
        }

        attacker.CombatStepRemainder += CombatTiming.StepsPerSecond;
        bool aimAdvanced = false;
        while (attacker.CombatStepRemainder >= GameRules.TicksPerSecond)
        {
            attacker.CombatStepRemainder -= GameRules.TicksPerSecond;
            // Suicide preparation remains on the simulation clock and must only be armed once.
            if (attacker.IsDestroyed || attacker is MobileEntity { IsPreparingSuicide: true })
            {
                continue;
            }
            if (attacker.FiringSteps > 0)
            {
                attacker.FiringSteps--;
                int elapsedSteps = GetFiringDurationSteps(attacker, 0) - attacker.FiringSteps;
                AdvanceFiringFrame(attacker, definition, weapons, evaluator, acquisition, index,
                    elapsedSteps, ref aimAdvanced);
                if (attacker.FiringSteps == 0)
                {
                    CompleteFiringAnimation(attacker, definition);
                }
                continue;
            }
            if (attacker.AttackCooldownSteps > 0)
            {
                attacker.AttackCooldownSteps--;
            }
            if (attacker.SecondaryAttackCooldownSteps > 0)
            {
                attacker.SecondaryAttackCooldownSteps--;
            }
            AdvanceFiringFrame(attacker, definition, weapons, evaluator, acquisition, index, null, ref aimAdvanced);
        }
    }

    /// <summary>Limit guns to the forward cone and drop bombs just before passing overhead.</summary>
    private static bool CanFireOnPass(Aircraft aircraft, AttackTarget target, WeaponDefinition weapon)
    {
        if (aircraft.FlightState != AircraftFlightState.Flying)
        {
            return false;
        }

        int range = CombatGeometry.DistanceInPixels(aircraft.Position, target.Position);
        byte bearing = KkndDirectionAngle.FromVector(
            target.Position.X.RawValue - aircraft.Position.X.RawValue,
            target.Position.Y.RawValue - aircraft.Position.Y.RawValue, aircraft.BodyAngle);
        int error = Math.Abs(UnitTurning.GetSignedDifference(aircraft.BodyAngle, bearing));
        return weapon.Kind == ProjectileKind.Bomb
            ? range <= 16 || range <= 56 && error <= 28
            : error <= 20;
    }

    /// <summary>Starts a ready firing animation or dispatches its current frame events.</summary>
    /// <remarks>Range and target validity are checked at each event. A lost target skips shots
    /// but does not bypass the animation's remaining time or its subsequent reload.</remarks>
    private void AdvanceFiringFrame(
        DamageableEntity attacker,
        CombatDefinition definition,
        IReadOnlyList<WeaponDefinition> weapons,
        AttackEvaluator evaluator,
        TargetAcquisition acquisition,
        CombatTickIndex index,
        int? elapsedSteps,
        ref bool aimAdvanced)
    {

        AttackTarget? resolved = _targets.ResolveTarget(attacker, definition, weapons, evaluator, acquisition);
        if (resolved is not AttackTarget target)
        {
            if (!aimAdvanced)
            {
                TrackVehicleBody(attacker);
            }
            aimAdvanced = true;
            return;
        }

        if (attacker is Aircraft aircraft && !CanFireOnPass(aircraft, target, weapons[0]))
        {
            return;
        }

        var attackChannels = new List<(int ChannelIndex, WeaponDefinition Weapon, AttackTarget Target)>(
            weapons.Count);
        for (int channelIndex = 0; channelIndex < weapons.Count; channelIndex++)
        {
            if (CombatTargetResolver.ResolveAttackChannel(
                    channelIndex,
                    attacker,
                    definition,
                    weapons[channelIndex],
                    target,
                    evaluator) is { } channel)
            {
                attackChannels.Add(channel);
            }
        }

        if (attackChannels.Count == 0)
        {
            if (!aimAdvanced)
            {
                TrackVehicleBody(attacker);
            }
            aimAdvanced = true;
            return;
        }

        if (attacker is Aircraft { Sortie: { } sortie } bomber)
        {
            if (bomber.PendingActionKind == UnitActionKind.Attack && !sortie.Unavailable &&
                sortie.Released < BomberSortie.BombsPerPass && bomber.AttackCooldownSteps == 0)
            {
                var channel = attackChannels[0];
                var rack = MuzzleCatalog.GetMuzzles(bomber.DefinitionId, channel.ChannelIndex,
                    bomber.BodyAngle, sortie.Released);
                _weapons.Fire(bomber, channel.Weapon, channel.Target, channel.ChannelIndex, index, rack);
                sortie.RecordRelease();
                bomber.AttackCooldownSteps = CombatTiming.FromSimulationTicks(4);
            }

            return;
        }

        // A valid shot direction keeps priority throughout the complete firing cycle, including
        // its cooldown. Only a vehicle without a shot direction lets its turret follow the body.
        bool isOnTarget = aimAdvanced
            ? TurretController.IsOnTarget(attacker, attackChannels[0].Target.Position)
            : TurretController.TrackTarget(attacker, attackChannels[0].Target.Position);
        aimAdvanced = true;
        if (!isOnTarget || (elapsedSteps is null && attacker.AttackCooldownSteps > 0))
        {
            return;
        }

        if (elapsedSteps is null)
        {
            // Suicide weapons have their own simulation-driven preparation state.
            if (attackChannels[0].Weapon.Kind == ProjectileKind.SelfDestruct)
            {
                _selfDestruct.ArmSelfDestruct(attacker, attackChannels[0].Weapon, target.Position, index);
                return;
            }
            attacker.FiringStartAngle = GetAimAngle(attacker, attackChannels[0].Target);
            attacker.FiringSteps = GetFiringDurationSteps(attacker, 0);
            elapsedSteps = 0;
        }

        int? prototypeWeaponIndex = CombatLoadoutResolver.TryGetUpperAssembly(attacker, out var assembly)
            ? assembly.WeaponIndex : null;
        foreach ((int channelIndex, WeaponDefinition weapon, AttackTarget channelTarget) in attackChannels)
        {
            foreach (IReadOnlyList<MuzzleOffset> muzzles in MuzzleCatalog.GetFiringEvents(
                GetDefinitionId(attacker), channelIndex, prototypeWeaponIndex,
                GetAimAngle(attacker, channelTarget), elapsedSteps.Value, attacker.FiringStartAngle))
            {
                _weapons.Fire(attacker, weapon, channelTarget, channelIndex, index, muzzles);
            }
        }

        CombatTargetResolver.ReleaseDeadTarget(attacker, target);
    }

    /// <summary>
    /// Lets an attached vehicle turret follow the current body direction.
    /// </summary>
    /// <param name="attacker">The potential vehicle to update.</param>
    private static void TrackVehicleBody(DamageableEntity attacker)
    {
        if (attacker is Vehicle { HasMountedAction: false } vehicle)
        {
            TurretController.TrackBody(vehicle);
        }
    }

    /// <summary>
    /// Gets how long one shot of an entity stays visible.
    /// </summary>
    /// <param name="attacker">The firing entity.</param>
    /// <param name="channelIndex">The zero-based attack channel.</param>
    /// <returns>The positive number of 30-Hz steps the firing animation occupies.</returns>
    private static int GetFiringDurationSteps(DamageableEntity attacker, int channelIndex)
    {
        int? weapon = CombatLoadoutResolver.TryGetUpperAssembly(attacker, out var assembly)
            ? assembly.WeaponIndex : null;
        return MuzzleCatalog.GetFiringDurationSteps(GetDefinitionId(attacker), channelIndex, weapon,
            attacker.FiringStartAngle);
    }

    /// <summary>Gets the object-definition identifier of one attacker.</summary>
    /// <param name="attacker">The entity to inspect.</param>
    /// <returns>The identifier, or minus one for an entity that has no definition.</returns>
    private static int GetDefinitionId(DamageableEntity attacker) => attacker switch
    {
        MobileEntity unit => unit.DefinitionId,
        Tower tower => tower.DefinitionId,
        _ => -1,
    };

    /// <summary>
    /// Gets the angle the weapon of one entity points at.
    /// </summary>
    /// <param name="attacker">The firing entity.</param>
    /// <param name="target">The entity being shot at.</param>
    /// <returns>The eight-bit clockwise angle selecting the firing frame.</returns>
    /// <remarks>
    /// A turret aims independently of the body it sits on and has to have finished turning
    /// before the shot goes off, so its own angle selects the frame. Anything else brings its
    /// whole weapon to bear on the target, so the line to the target selects it.
    /// </remarks>
    private static byte GetAimAngle(DamageableEntity attacker, AttackTarget target) =>
        attacker.SecondarySprite is SecondarySpriteState turret
            ? turret.Angle
            : KkndDirectionAngle.FromVector(
                (target.Position.X - attacker.Position.X).RawValue,
                (target.Position.Y - attacker.Position.Y).RawValue,
                fallback: 0);

    /// <summary>
    /// Counts one completed animation and starts the shared veteran-adjusted volley delay.
    /// </summary>
    /// <param name="attacker">The entity that fired.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    private static void CompleteFiringAnimation(
        DamageableEntity attacker,
        CombatDefinition definition)
    {
        bool volleyComplete = ++attacker.VolleyShotIndex >= definition.ShotsPerVolley;
        if (volleyComplete)
        {
            attacker.VolleyShotIndex = 0;
        }

        attacker.AttackCooldownSteps = VeterancyTables.GetOriginalDelaySteps(
            volleyComplete ? definition.RawReloadTime : definition.RawFireDelay,
            attacker.VeteranRank);
        attacker.SecondaryVolleyShotIndex = attacker.VolleyShotIndex;
        attacker.SecondaryAttackCooldownSteps = attacker.AttackCooldownSteps;
    }
}
