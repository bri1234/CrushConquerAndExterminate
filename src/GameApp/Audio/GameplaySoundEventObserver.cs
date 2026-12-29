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

using System.Diagnostics.CodeAnalysis;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameApp.Audio;

/// <summary>
/// Detects confirmed local sound events by comparing consecutive deterministic states.
/// </summary>
internal sealed class GameplaySoundEventObserver
{
    private readonly Dictionary<Guid, StructureSnapshot> _structures = [];
    private readonly Dictionary<Guid, UpgradeSnapshot> _upgrades = [];
    private readonly Dictionary<Guid, uint> _shotCounters = [];
    private readonly HashSet<Guid> _impactEffects = [];
    private readonly HashSet<Guid> _destroyedEntities = [];
    private readonly Dictionary<(Guid PylonId, bool Horizontal), bool> _fenceArcs = [];
    private readonly Dictionary<Guid, int> _attackWarningTicks = [];
    private readonly Dictionary<Guid, int> _extractorOil = [];
    private readonly Dictionary<Guid, TankerState> _tankerStates = [];
    private LockstepGameState? _state;
    private int _localPlayerId;

    /// <summary>The sound of an energy fence switching its arc off for an own unit.</summary>
    private const int FenceArcSwitchedOffSoundId = 172;

    /// <summary>The sound of an energy fence switching its arc back on.</summary>
    private const int FenceArcSwitchedOnSoundId = 171;

    /// <summary>
    /// The number of ticks one building stays silent after warning about an attack.
    /// </summary>
    private const int AttackWarningLockoutTicks = 2000;

    /// <summary>
    /// The remaining oil below which a starting loading cycle warns about the source.
    /// </summary>
    private const int LowOilThreshold = 2000;

    /// <summary>
    /// Establishes a baseline without generating sounds for pre-existing state.
    /// </summary>
    /// <param name="state">The active state, or null when leaving a match.</param>
    /// <param name="localPlayerId">The local player identifier when a state is supplied.</param>
    internal void Reset(LockstepGameState? state = null, int localPlayerId = 0)
    {
        _state = state;
        _localPlayerId = localPlayerId;
        _structures.Clear();
        _upgrades.Clear();
        _shotCounters.Clear();
        _impactEffects.Clear();
        _destroyedEntities.Clear();
        _fenceArcs.Clear();
        _attackWarningTicks.Clear();
        _extractorOil.Clear();
        _tankerStates.Clear();
        if (state is null)
        {
            return;
        }

        if (!state.Production.Players.ContainsKey(localPlayerId))
        {
            throw new ArgumentOutOfRangeException(nameof(localPlayerId));
        }

        CaptureStructures(state);
        CaptureUpgrades(state);
        CaptureCombat(state);
        CaptureFenceArcs(state);
        CaptureOilExtraction(state);
    }

    /// <summary>
    /// Compares the current state with the prior observation and advances the baseline.
    /// </summary>
    /// <param name="state">The current deterministic state.</param>
    /// <param name="localPlayerId">The local player identifier.</param>
    /// <returns>The presentation events detected since the previous observation.</returns>
    internal IReadOnlyList<GameplaySoundEvent> Observe(
        LockstepGameState state,
        int localPlayerId)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!ReferenceEquals(_state, state) || _localPlayerId != localPlayerId)
        {
            Reset(state, localPlayerId);
            return [];
        }

        var events = new List<GameplaySoundEvent>();
        ObserveStructures(state, events);
        ObserveOilExtraction(state, events);
        ObserveUpgrades(state, events);
        ObserveCombat(state, events);
        ObserveFenceArcs(state, events);
        return events;
    }

    /// <summary>
    /// Detects shots fired and shots landing since the previous observation.
    /// </summary>
    /// <param name="state">The current state.</param>
    /// <param name="events">The destination event list.</param>
    /// <remarks>
    /// Combat is not filtered by owner: hearing an attack begin is exactly how a player finds
    /// out about it. A shot is recognised by its shooter's counter advancing rather than by the
    /// projectile itself, because an instant-hit weapon never has a projectile to observe.
    /// </remarks>
    private void ObserveCombat(
        LockstepGameState state,
        List<GameplaySoundEvent> events)
    {
        foreach (DamageableEntity entity in state.Map.Entities.OfType<DamageableEntity>())
        {
            if (entity.IsDestroyed &&
                entity.DestructionSoundId >= 0 &&
                !_destroyedEntities.Contains(entity.Id))
            {
                events.Add(new GameplaySoundEvent(
                    GameplaySoundEventKind.Destruction,
                    entity.Position,
                    entity.DestructionSoundId));
            }

            if (!_shotCounters.TryGetValue(entity.Id, out uint previousShots) ||
                entity.ShotSequence == previousShots ||
                !TryGetWeapon(entity, out WeaponDefinition? weapon) ||
                weapon.LaunchSoundId < 0)
            {
                continue;
            }

            events.Add(new GameplaySoundEvent(
                GameplaySoundEventKind.WeaponFired,
                entity.Position,
                weapon.LaunchSoundId));
        }

        foreach (VisualEffectEntity effect in state.Map.Entities.OfType<VisualEffectEntity>())
        {
            if (_impactEffects.Contains(effect.Id))
            {
                continue;
            }

            if (effect.SoundId >= 0)
            {
                events.Add(new GameplaySoundEvent(
                    GameplaySoundEventKind.Destruction,
                    effect.Position,
                    effect.SoundId));
                continue;
            }

            if (
                effect.SourceWeaponId < 0 ||
                !WeaponCatalog.TryGet(effect.SourceWeaponId, out WeaponDefinition? weapon) ||
                weapon.ImpactSoundId < 0)
            {
                continue;
            }

            events.Add(new GameplaySoundEvent(
                GameplaySoundEventKind.WeaponImpact,
                effect.Position,
                weapon.ImpactSoundId));
        }

        CaptureCombat(state);
    }

    /// <summary>
    /// Detects energy fences switching their arcs on or off.
    /// </summary>
    /// <param name="state">The current state.</param>
    /// <param name="events">The destination event list.</param>
    private void ObserveFenceArcs(
        LockstepGameState state,
        List<GameplaySoundEvent> events)
    {
        foreach (Fence pylon in state.Map.Entities.OfType<Fence>())
        {
            AddFenceArcEvent(state, pylon, pylon.ArcToRight, horizontal: true, events);
            AddFenceArcEvent(state, pylon, pylon.ArcDown, horizontal: false, events);
        }

        CaptureFenceArcs(state);
    }

    /// <summary>
    /// Adds the switching sound of one arc when its state has changed.
    /// </summary>
    /// <param name="state">The current state.</param>
    /// <param name="pylon">The pylon holding the arc.</param>
    /// <param name="arc">The arc, when one stands.</param>
    /// <param name="horizontal">Whether the arc runs to the right instead of downwards.</param>
    /// <param name="events">The destination event list.</param>
    private void AddFenceArcEvent(
        LockstepGameState state,
        Fence pylon,
        FenceArc? arc,
        bool horizontal,
        List<GameplaySoundEvent> events)
    {
        if (arc is null ||
            !_fenceArcs.TryGetValue((pylon.Id, horizontal), out bool wasSuppressed) ||
            wasSuppressed == arc.IsSuppressed)
        {
            return;
        }

        FixedVector2 position = state.Map.TryGetEntity(arc.PartnerId, out GameEntity? partner)
            ? FixedVector2.FromRaw(
                (pylon.Position.X.RawValue + partner.Position.X.RawValue) / 2,
                (pylon.Position.Y.RawValue + partner.Position.Y.RawValue) / 2)
            : pylon.Position;
        events.Add(new GameplaySoundEvent(
            GameplaySoundEventKind.FenceArcSwitched,
            position,
            arc.IsSuppressed ? FenceArcSwitchedOffSoundId : FenceArcSwitchedOnSoundId));
    }

    /// <summary>
    /// Captures the on and off states of every standing arc.
    /// </summary>
    /// <param name="state">The state to capture.</param>
    private void CaptureFenceArcs(LockstepGameState state)
    {
        _fenceArcs.Clear();
        foreach (Fence pylon in state.Map.Entities.OfType<Fence>())
        {
            if (pylon.ArcToRight is FenceArc right)
            {
                _fenceArcs[(pylon.Id, true)] = right.IsSuppressed;
            }

            if (pylon.ArcDown is FenceArc down)
            {
                _fenceArcs[(pylon.Id, false)] = down.IsSuppressed;
            }
        }
    }

    /// <summary>
    /// Captures the shot counters and impact effects present in one state.
    /// </summary>
    /// <param name="state">The state to capture.</param>
    private void CaptureCombat(LockstepGameState state)
    {
        _shotCounters.Clear();
        _impactEffects.Clear();
        _destroyedEntities.Clear();
        foreach (GameEntity entity in state.Map.Entities)
        {
            switch (entity)
            {
                case DamageableEntity damageable:
                    _shotCounters[damageable.Id] = damageable.ShotSequence;
                    if (damageable.IsDestroyed)
                    {
                        _destroyedEntities.Add(damageable.Id);
                    }
                    break;

                case VisualEffectEntity effect:
                    _impactEffects.Add(effect.Id);
                    break;
            }
        }
    }

    /// <summary>
    /// Gets the primary weapon of one entity, when it has one.
    /// </summary>
    /// <param name="entity">The entity to inspect.</param>
    /// <param name="weapon">Receives the weapon descriptor.</param>
    /// <returns>Whether the entity carries a weapon.</returns>
    private static bool TryGetWeapon(
        DamageableEntity entity,
        [NotNullWhen(true)] out WeaponDefinition? weapon)
    {
        weapon = null;
        if (!CombatLoadoutResolver.TryResolve(entity, out CombatDefinition? definition) ||
            !definition.IsArmed)
        {
            return false;
        }

        weapon = WeaponCatalog.Get(definition.WeaponIds[0]);
        return true;
    }

    /// <summary>
    /// Detects local lifecycle transitions and replaces the structure baseline.
    /// </summary>
    /// <param name="state">The current state.</param>
    /// <param name="events">The destination event list.</param>
    private void ObserveStructures(
        LockstepGameState state,
        List<GameplaySoundEvent> events)
    {
        StructureEntity[] currentStructures = state.Map.Entities
            .OfType<StructureEntity>()
            .ToArray();
        foreach (StructureEntity structure in currentStructures.Where(
                     structure => structure.OwnerId == _localPlayerId))
        {
            if (!_structures.TryGetValue(structure.Id, out StructureSnapshot previous))
            {
                if (structure.State == StructureState.Constructing)
                {
                    events.Add(new GameplaySoundEvent(
                        GameplaySoundEventKind.ConstructionStarted));
                }

                continue;
            }

            AddAttackWarning(state, structure, previous, events);
            if (structure.State == previous.State)
            {
                continue;
            }

            GameplaySoundEventKind? kind = structure.State switch
            {
                StructureState.Operational => GameplaySoundEventKind.BuildingCompleted,
                StructureState.Destroying => GameplaySoundEventKind.BuildingDestroyed,
                StructureState.Recycling => GameplaySoundEventKind.BuildingRecycled,
                _ => null,
            };
            if (kind is GameplaySoundEventKind eventKind)
            {
                events.Add(new GameplaySoundEvent(
                    eventKind,
                    IsOilExtractor: IsOilExtractor(structure)));
            }
        }

        _structures.Clear();
        foreach (StructureEntity structure in currentStructures)
        {
            _structures.Add(
                structure.Id,
                new StructureSnapshot(structure.State, structure.HitPoints));
        }

        ForgetWarningsOfGoneStructures();
    }

    /// <summary>
    /// Warns once per lockout period that an own building is losing hit points.
    /// </summary>
    /// <param name="state">The current state.</param>
    /// <param name="structure">The observed own structure.</param>
    /// <param name="previous">Its state at the previous observation.</param>
    /// <param name="events">The destination event list.</param>
    private void AddAttackWarning(
        LockstepGameState state,
        StructureEntity structure,
        StructureSnapshot previous,
        List<GameplaySoundEvent> events)
    {
        if (structure.HitPoints >= previous.HitPoints ||
            structure.State is not (StructureState.Constructing or StructureState.Operational))
        {
            return;
        }

        if (_attackWarningTicks.TryGetValue(structure.Id, out int lastWarningTick) &&
            state.CurrentTick - lastWarningTick < AttackWarningLockoutTicks)
        {
            return;
        }

        _attackWarningTicks[structure.Id] = state.CurrentTick;
        events.Add(new GameplaySoundEvent(
            GameplaySoundEventKind.BuildingAttacked,
            IsOilExtractor: IsOilExtractor(structure)));
    }

    /// <summary>
    /// Drops the warning lockouts of structures that have left the map.
    /// </summary>
    private void ForgetWarningsOfGoneStructures()
    {
        if (_attackWarningTicks.Count == 0)
        {
            return;
        }

        foreach (Guid goneId in _attackWarningTicks.Keys
                     .Where(id => !_structures.ContainsKey(id))
                     .ToArray())
        {
            _attackWarningTicks.Remove(goneId);
        }
    }

    /// <summary>
    /// Determines whether a structure is an oil extractor with its own sound row.
    /// </summary>
    /// <param name="structure">The structure to classify.</param>
    /// <returns>Whether to use extractor announcements for this building.</returns>
    private static bool IsOilExtractor(StructureEntity structure) =>
        structure is Building { IsOilExtractor: true };

    /// <summary>
    /// Detects an almost exhausted and an exhausted own oil source.
    /// </summary>
    /// <param name="state">The current state.</param>
    /// <param name="events">The destination event list.</param>
    private void ObserveOilExtraction(
        LockstepGameState state,
        List<GameplaySoundEvent> events)
    {
        foreach (Building extractor in state.Map.Entities.OfType<Building>())
        {
            if (!extractor.IsOilExtractor ||
                extractor.OwnerId != _localPlayerId ||
                extractor.OilContent != 0 ||
                !_extractorOil.TryGetValue(extractor.Id, out int previousOil) ||
                previousOil == 0)
            {
                continue;
            }

            events.Add(new GameplaySoundEvent(GameplaySoundEventKind.ResourceDepleted));
        }

        foreach (Vehicle tanker in state.Map.Entities.OfType<Vehicle>())
        {
            if (!tanker.IsTanker ||
                tanker.OwnerId != _localPlayerId ||
                tanker.TankerState != TankerState.Loading ||
                !_tankerStates.TryGetValue(tanker.Id, out TankerState previousState) ||
                previousState == TankerState.Loading ||
                tanker.TankerTargetEntityId is not Guid sourceId ||
                !state.Map.TryGetEntity(sourceId, out GameEntity? target) ||
                target is not Building { IsOilExtractor: true } source ||
                source.OilContent <= 0 ||
                source.OilContent >= LowOilThreshold)
            {
                continue;
            }

            events.Add(new GameplaySoundEvent(GameplaySoundEventKind.ResourceLow));
        }

        CaptureOilExtraction(state);
    }

    /// <summary>
    /// Captures the remaining oil of every extractor and the state of every tanker.
    /// </summary>
    /// <param name="state">The state to capture.</param>
    private void CaptureOilExtraction(LockstepGameState state)
    {
        _extractorOil.Clear();
        _tankerStates.Clear();
        foreach (GameEntity entity in state.Map.Entities)
        {
            switch (entity)
            {
                case Building { IsOilExtractor: true } extractor:
                    _extractorOil[extractor.Id] = extractor.OilContent;
                    break;

                case Vehicle { IsTanker: true } tanker:
                    _tankerStates[tanker.Id] = tanker.TankerState;
                    break;
            }
        }
    }

    /// <summary>
    /// Detects local research start, pause, resume, and confirmed completion transitions.
    /// </summary>
    /// <param name="state">The current state.</param>
    /// <param name="events">The destination event list.</param>
    private void ObserveUpgrades(
        LockstepGameState state,
        List<GameplaySoundEvent> events)
    {
        ProductionOrder[] currentUpgrades = state.Production.Orders
            .Where(order => order.Kind == ProductionOrderKind.BuildingUpgrade)
            .ToArray();
        foreach (ProductionOrder order in currentUpgrades.Where(
                     order => order.PlayerId == _localPlayerId))
        {
            if (!_upgrades.TryGetValue(order.Id, out UpgradeSnapshot previous))
            {
                if (!order.IsPaused)
                {
                    events.Add(new GameplaySoundEvent(GameplaySoundEventKind.ResearchStarted));
                }

                continue;
            }

            if (previous.IsPaused != order.IsPaused)
            {
                events.Add(new GameplaySoundEvent(
                    order.IsPaused
                        ? GameplaySoundEventKind.ResearchPaused
                        : GameplaySoundEventKind.ResearchStarted));
            }
        }

        foreach (UpgradeSnapshot previous in _upgrades.Values.Where(
                     upgrade => upgrade.PlayerId == _localPlayerId &&
                         currentUpgrades.All(order => order.Id != upgrade.Id)))
        {
            int currentLevel = GetUpgradeLevel(
                state,
                previous.TargetEntityId);
            if (currentLevel > previous.Level)
            {
                events.Add(new GameplaySoundEvent(GameplaySoundEventKind.ResearchCompleted));
            }
        }

        _upgrades.Clear();
        CaptureUpgrades(state);
    }

    /// <summary>
    /// Captures all current structure lifecycle states.
    /// </summary>
    /// <param name="state">The state to capture.</param>
    private void CaptureStructures(LockstepGameState state)
    {
        foreach (StructureEntity structure in state.Map.Entities.OfType<StructureEntity>())
        {
            _structures.Add(
                structure.Id,
                new StructureSnapshot(structure.State, structure.HitPoints));
        }
    }

    /// <summary>
    /// Captures every current building-upgrade order and its target level.
    /// </summary>
    /// <param name="state">The state to capture.</param>
    private void CaptureUpgrades(LockstepGameState state)
    {
        foreach (ProductionOrder order in state.Production.Orders.Where(
                     order => order.Kind == ProductionOrderKind.BuildingUpgrade))
        {
            _upgrades.Add(order.Id, new UpgradeSnapshot(
                order.Id,
                order.PlayerId,
                order.TargetEntityId,
                order.IsPaused,
                GetUpgradeLevel(
                    state,
                    order.TargetEntityId)));
        }
    }

    /// <summary>
    /// Gets the current level of an upgrade target.
    /// </summary>
    /// <param name="state">The current state.</param>
    /// <param name="targetEntityId">The optional concrete target building.</param>
    /// <returns>The current level, or -1 when the target no longer exists.</returns>
    private static int GetUpgradeLevel(
        LockstepGameState state,
        Guid? targetEntityId)
    {
        return state.Map.Entities.OfType<Building>().FirstOrDefault(
            building => building.Id == targetEntityId)?.UpgradeLevel ?? -1;
    }

    /// <summary>Stores the prior lifecycle state and health of one structure.</summary>
    /// <param name="State">The prior lifecycle state.</param>
    /// <param name="HitPoints">The prior hit points.</param>
    private readonly record struct StructureSnapshot(StructureState State, int HitPoints);

    /// <summary>Stores the prior state and affected level of one upgrade.</summary>
    /// <param name="Id">The order identifier.</param>
    /// <param name="PlayerId">The owning player.</param>
    /// <param name="TargetEntityId">The target building identifier.</param>
    /// <param name="IsPaused">Whether research was paused.</param>
    /// <param name="Level">The affected level before the next observation.</param>
    private readonly record struct UpgradeSnapshot(
        Guid Id,
        int PlayerId,
        Guid? TargetEntityId,
        bool IsPaused,
        int Level);
}
