/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.Production;

namespace GameCoreLib.Combat.Destruction;

/// <summary>Advances the independently persisted destruction state machines of map entities.</summary>
internal sealed class DestructionSystem
{
    internal const int BurningStepCount = 6;
    internal const int BurningStepDurationTicks = 2;
    internal const int BuildingLastEventTick = 31;
    private const int BuildingEventCount = 8;
    private const int BuildingEventTickRange = 32;
    private const int InfantryDeathSoundFirstId = 133;
    private const int InfantryDeathSoundCount = 5;
    internal const int CommonStructureDurationTicks = 8;
    internal const int GroundUnitDurationTicks = 8;

    private static readonly (int X, int Y)[] BurningDirections =
        [(0, -4), (3, -3), (4, 0), (3, 3), (0, 4), (-3, 3), (-4, 0), (-3, -3)];

    private readonly GameMap _map;
    private readonly DamageResolver _damage;
    private readonly EffectFactory _effects;
    private readonly ImpactCraterPlacer _craters;
    private readonly WreckageSystem _wreckage;

    /// <summary>Creates a destruction system sharing the current tick's damage collector.</summary>
    /// <param name="map">The map containing dying entities.</param>
    /// <param name="damage">The resolver used by crash and demolition blasts.</param>
    internal DestructionSystem(GameMap map, DamageResolver damage)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(damage);
        _map = map;
        _damage = damage;
        _effects = new EffectFactory(map);
        _craters = new ImpactCraterPlacer(map);
        _wreckage = new WreckageSystem(map, damage, _effects);
    }

    /// <summary>Advances all active sequences and initializes newly destroyed entities.</summary>
    /// <param name="index">The combat position index shared by this tick.</param>
    /// <returns>Whether an area-damage crash or demolition blast occurred.</returns>
    internal bool AdvanceTick(CombatTickIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        bool detonated = _wreckage.AdvanceTick(index);

        // Most ticks have nothing dying, so the sets are classified in one walk of the entity
        // list rather than one walk per phase. A completed sequence waits for the system that
        // owns it: a structure is taken by the building lifecycle, everything else by the
        // removal pass below, which only has to look at what this tick already touched.
        var active = new List<DamageableEntity>();
        var pending = new List<DamageableEntity>();
        var finished = new List<DamageableEntity>();
        foreach (DamageableEntity entity in _map.Entities.OfType<DamageableEntity>())
        {
            switch (entity.DestructionPhase)
            {
                case DestructionPhase.Pending:
                    pending.Add(entity);
                    break;

                case DestructionPhase.InfantryDeath:
                case DestructionPhase.InfantryBurning:
                case DestructionPhase.GroundUnitDeath:
                case DestructionPhase.StructureDeath:
                    active.Add(entity);
                    break;

                case DestructionPhase.Complete when entity is not StructureEntity:
                    finished.Add(entity);
                    break;
            }
        }

        active.Sort(CompareById);
        foreach (DamageableEntity entity in active)
        {
            AdvanceEntity(entity);
        }

        pending.Sort(CompareById);
        foreach (DamageableEntity entity in pending)
        {
            detonated |= Initialize(entity, index);
        }

        RemoveFinished(finished);
        RemoveFinished(active);
        RemoveFinished(pending);
        return detonated;
    }

    /// <summary>Removes every entity of one set that has reached the end of its sequence.</summary>
    /// <param name="entities">The candidates touched by this tick.</param>
    private void RemoveFinished(List<DamageableEntity> entities)
    {
        foreach (DamageableEntity entity in entities)
        {
            if (entity.DestructionPhase == DestructionPhase.Complete && entity is not StructureEntity)
            {
                _map.RemoveEntity(entity);
            }
        }
    }

    /// <summary>Orders two entities by the identifier the simulation iterates them in.</summary>
    private static int CompareById(DamageableEntity first, DamageableEntity second) =>
        first.Id.CompareTo(second.Id);

    /// <summary>Initializes one entity reported by the current damage resolver.</summary>
    /// <param name="entity">The entity that reached zero hit points.</param>
    /// <param name="index">The current combat position index.</param>
    /// <returns>Whether initialization applied area damage.</returns>
    internal bool InitializeDestroyed(DamageableEntity entity, CombatTickIndex index)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(index);
        return entity.DestructionPhase == DestructionPhase.Pending && _map.Entities.Contains(entity)
            ? Initialize(entity, index)
            : false;
    }

    /// <summary>Initializes the path selected by one destroyed entity's definition.</summary>
    private bool Initialize(DamageableEntity entity, CombatTickIndex index)
    {
        _effects.EnsureRandomStream(entity);
        int definitionId = GetDefinitionId(entity);
        if (!DestructionDefinitionCatalog.TryGet(definitionId, out DestructionDefinition? definition))
        {
            entity.EnterDestructionPhase(DestructionPhase.GroundUnitDeath);
            return false;
        }

        if (definition.Kind is DestructionKind.Aircraft or DestructionKind.OrionX)
        {
            // The wreck inherits the aircraft's horizontal velocity, which releasing the unit's
            // movement state would clear, and the aircraft leaves the map here anyway.
            return _wreckage.Detonate(
                entity,
                definition.Kind == DestructionKind.OrionX || entity is Aircraft { IsAirborne: true },
                index);
        }

        ReleaseGameplayState(entity);
        switch (definition.Kind)
        {
            case DestructionKind.Infantry:
                InitializeInfantry(entity, definition);
                return false;

            case DestructionKind.GroundUnit:
                bool demolitionDetonated = _wreckage.Detonate(entity, wasAirborne: false, index);
                int visibleSizeClass = CombatDefinitionCatalog.Get(definitionId).SizeClass +
                    (HasDemolitionModule(entity) ? 1 : 0);
                _effects.AddCommonEffects(entity, visibleSizeClass);
                entity.EnterDestructionPhase(DestructionPhase.GroundUnitDeath);
                return demolitionDetonated;

            case DestructionKind.Building:
                InitializeLargeBuilding(entity);
                return false;

            case DestructionKind.SmallStructure:
                _effects.AddCommonEffects(entity, CombatDefinitionCatalog.Get(definitionId).SizeClass);
                entity.EnterDestructionPhase(DestructionPhase.StructureDeath);
                return false;

            default:
                throw new InvalidOperationException(
                    $"Definition {definitionId} has unsupported destruction kind {definition.Kind}.");
        }
    }

    /// <summary>Initializes a normal or burning infantry death.</summary>
    private void InitializeInfantry(DamageableEntity entity, DestructionDefinition definition)
    {
        entity.SetDestructionSoundId(
            InfantryDeathSoundFirstId + entity.NextRandomBelow(InfantryDeathSoundCount));
        if (entity.DeathCause == EntityDeathCause.Burning && definition.SupportsBurningDeath)
        {
            _effects.AddBurningOverlay(entity);
            entity.EnterDestructionPhase(DestructionPhase.InfantryBurning);
            return;
        }

        StartInfantryDeathAnimation(entity, definition, useAlternative: false);
    }

    /// <summary>Selects the replacement sprite and exact raw selector of an infantry death.</summary>
    /// <remarks>
    /// Not every definition has a recovered death sequence. One without it has nothing left to
    /// show, so it finishes immediately instead of holding its last living frame for the length
    /// of an animation it does not have.
    /// </remarks>
    private static void StartInfantryDeathAnimation(
        DamageableEntity entity,
        DestructionDefinition definition,
        bool useAlternative)
    {
        int selector = useAlternative
            ? definition.AlternativeDeathSelector
            : definition.PrimaryDeathSelector;
        if (definition.ReplacementSpriteId < 0 || selector < 0)
        {
            entity.EnterDestructionPhase(DestructionPhase.Complete);
            return;
        }

        entity.SpriteId = definition.ReplacementSpriteId;
        entity.RawAnimationSelector = selector;
        entity.AnimationIndex = 0;
        entity.DirectionTableIndex = -1;
        entity.FrameIndex = 0;
        entity.SecondarySprite = null;
        entity.EnterDestructionPhase(DestructionPhase.InfantryDeath);
    }

    /// <summary>Initializes the main effects and eight-event schedule of a large building.</summary>
    private void InitializeLargeBuilding(DamageableEntity entity)
    {
        _effects.AddLargeBuildingMainEffects(entity);
        entity.SetDestructionEventTicks(Enumerable
            .Range(0, BuildingEventCount)
            .Select(_ => entity.NextRandomBelow(BuildingEventTickRange)));
        if (entity is StructureEntity structure)
        {
            _craters.PlaceAround(structure);
        }

        entity.EnterDestructionPhase(DestructionPhase.StructureDeath);
        SpawnDueBuildingEvents(entity, elapsedTick: 0);
    }

    /// <summary>Advances one already initialized main-entity sequence.</summary>
    private void AdvanceEntity(DamageableEntity entity)
    {
        switch (entity.DestructionPhase)
        {
            case DestructionPhase.InfantryBurning:
                AdvanceBurningInfantry(entity);
                break;

            case DestructionPhase.InfantryDeath:
                entity.AdvanceDestructionTick();
                if (entity.DestructionElapsedTicks >=
                    DestructionDefinitionCatalog.Get(GetDefinitionId(entity)).VisualDurationTicks)
                {
                    entity.EnterDestructionPhase(DestructionPhase.Complete);
                }

                break;

            case DestructionPhase.GroundUnitDeath:
                entity.AdvanceDestructionTick();
                if (entity.DestructionElapsedTicks >= GroundUnitDurationTicks)
                {
                    entity.EnterDestructionPhase(DestructionPhase.Complete);
                }

                break;

            case DestructionPhase.StructureDeath:
                AdvanceStructure(entity);
                break;

            default:
                throw new InvalidOperationException(
                    $"Entity {entity.Id} has unsupported destruction phase {entity.DestructionPhase}.");
        }
    }

    /// <summary>Advances one of the six short random burning movements.</summary>
    private static void AdvanceBurningInfantry(DamageableEntity entity)
    {
        entity.AdvanceDestructionTick();
        if (entity.DestructionElapsedTicks % BurningStepDurationTicks != 0)
        {
            return;
        }

        if (entity.DestructionStep < BurningStepCount)
        {
            (int x, int y) = BurningDirections[entity.NextRandomBelow(BurningDirections.Length)];
            entity.Position = new FixedVector2(
                entity.Position.X + Fixed64.FromInt32(x),
                entity.Position.Y + Fixed64.FromInt32(y));
            entity.AdvanceDestructionStep();
        }

        if (entity.DestructionStep >= BurningStepCount)
        {
            DestructionDefinition definition = DestructionDefinitionCatalog.Get(GetDefinitionId(entity));
            StartInfantryDeathAnimation(entity, definition, useAlternative: true);
        }
    }

    /// <summary>Advances a large or common stationary-structure destruction.</summary>
    private void AdvanceStructure(DamageableEntity entity)
    {
        entity.AdvanceDestructionTick();
        if (!IsLargeBuilding(entity))
        {
            if (entity.DestructionElapsedTicks >= CommonStructureDurationTicks)
            {
                entity.EnterDestructionPhase(DestructionPhase.Complete);
            }

            return;
        }

        SpawnDueBuildingEvents(entity, entity.DestructionElapsedTicks);
        if (entity.DestructionElapsedTicks > BuildingLastEventTick)
        {
            entity.EnterDestructionPhase(DestructionPhase.Complete);
        }
    }

    /// <summary>Gets whether one entity runs the eight-event large building sequence.</summary>
    private static bool IsLargeBuilding(DamageableEntity entity) =>
        DestructionDefinitionCatalog.TryGet(
            GetDefinitionId(entity),
            out DestructionDefinition? definition) &&
        definition.Kind == DestructionKind.Building;

    /// <summary>Spawns every building event assigned to one absolute elapsed tick.</summary>
    private void SpawnDueBuildingEvents(DamageableEntity entity, int elapsedTick)
    {
        if (entity is not StructureEntity structure)
        {
            return;
        }

        for (int eventIndex = 0; eventIndex < entity.DestructionEventTicks.Count; eventIndex++)
        {
            if (entity.DestructionEventTicks[eventIndex] != elapsedTick)
            {
                continue;
            }

            _effects.AddBuildingSubExplosion(entity, EffectFactory.NextFootprintPosition(structure));
            entity.AdvanceDestructionStep();
        }
    }

    /// <summary>Clears actions and target relationships without removing visible attachments.</summary>
    private static void ReleaseGameplayState(DamageableEntity entity)
    {
        switch (entity)
        {
            case MobileEntity mobile:
                mobile.CancelSuicidePreparation();
                mobile.CancelActionAndMovement();
                break;

            case Tower tower:
                tower.TargetEntityId = null;
                break;
        }
    }

    /// <summary>Gets the stable definition identifier carried by a damageable entity.</summary>
    private static int GetDefinitionId(DamageableEntity entity) => entity switch
    {
        MobileEntity mobile => mobile.DefinitionId,
        StructureEntity structure => structure.DefinitionId,
        _ => -1,
    };

    /// <summary>Gets whether a modular unit carries the demolition support module.</summary>
    private static bool HasDemolitionModule(DamageableEntity entity) =>
        entity is MobileEntity mobile && SupportModules.Has(mobile, PrototypeSupportModules.Demolition);
}
