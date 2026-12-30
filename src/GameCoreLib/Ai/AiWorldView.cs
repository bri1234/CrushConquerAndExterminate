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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Ai;

/// <summary>
/// The match situation of one decision, seen from a single computer player's perspective.
/// </summary>
/// <remarks>
/// <para>
/// One instance belongs to exactly one decision and is discarded afterwards. The entity lists are
/// collected in a single pass so that a computer player scanning them repeatedly stays cheap.
/// Its live-backed rule queries must not be retained, used asynchronously, or passed to another
/// thread. Immutable observations, definitions, and completed query results may be retained.
/// </para>
/// <para>
/// Everything here is meant to be read, and a computer player expresses every change as a command.
/// Implementations use the immutable observations, <see cref="MapView"/>, <see cref="Spatial"/>,
/// and <see cref="Transport"/> without receiving live gameplay objects.
/// </para>
/// </remarks>
public sealed class AiWorldView
{
    private readonly LockstepGameState _state;
    private readonly PlayerProductionState _player;
    private readonly ProductionAvailabilityService _availability;
    private readonly AiDecisionScope _decisionScope;
    private IReadOnlyList<ProductionDefinition>? _visibleProducts;

    /// <summary>The omniscient spatial queries of this decision, created on first use.</summary>
    private AiSpatialQueries? _omniscientSpatial;

    /// <summary>Gets the observing player slot.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the observing player's faction.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the observing player's currently available resources.</summary>
    public int Resources
    {
        get;
    }

    /// <summary>Gets the most recently completed simulation tick.</summary>
    public int CurrentTick
    {
        get;
    }

    /// <summary>
    /// Gets the log through which the player may explain this decision to a diagnostics sink.
    /// </summary>
    /// <remarks>It is disabled unless a host records the match.</remarks>
    public AiDecisionLog Decisions
    {
        get;
    }

    /// <summary>Gets an immutable terrain and visibility snapshot without gameplay entities.</summary>
    public AiMapView MapView
    {
        get;
    }

    /// <summary>Gets fog-of-war-safe spatial rule queries for this decision.</summary>
    public AiSpatialQueries Spatial
    {
        get;
    }

    /// <summary>Gets transport rule queries restricted to the observing player's units.</summary>
    public AiTransportQueries Transport
    {
        get;
    }

    /// <summary>Gets the victory rule selected for the match.</summary>
    public MultiplayerVictoryMode VictoryMode
    {
        get;
    }

    /// <summary>Gets the visibility rule selected for the match.</summary>
    /// <remarks>
    /// The observation lists and <see cref="Spatial"/> already obey the mode, so a computer
    /// player never needs it to stay honest. What it decides is how much work is worth doing:
    /// with <see cref="MultiplayerFogOfWarMode.Off"/> nothing is ever unexplored and no contact
    /// is ever remembered rather than seen, so exploration goals and confidence decay have
    /// nothing to act on and can be skipped instead of evaluated to zero every decision.
    /// </remarks>
    public MultiplayerFogOfWarMode FogOfWarMode
    {
        get;
    }

    /// <summary>Gets immutable match participant snapshots ordered by player identifier.</summary>
    public IReadOnlyList<AiPlayerObservation> Players
    {
        get;
    }

    /// <summary>Gets the observing player's maximum permitted technology level.</summary>
    public int MaximumTechnologyLevel
    {
        get;
    }

    /// <summary>Gets the observing player's current faction-wide weapons upgrade level.</summary>
    public int WeaponsUpgradeLevel => WeaponsBuildingLevel.Get(OwnStructureObservations, PlayerId);

    /// <summary>Gets how many entities of other players this player has destroyed.</summary>
    /// <remarks>
    /// The counter is simulation state and travels in the snapshot, so a computer player reasoning
    /// about its own record stays reproducible across a rerun and a restore.
    /// </remarks>
    public int Kills
    {
        get;
    }

    /// <summary>Gets how many own entities this player has lost.</summary>
    public int Losses
    {
        get;
    }

    /// <summary>Gets detached identifiers whose destruction this player witnessed, including earlier ticks.</summary>
    public IReadOnlySet<Guid> ObservedDestroyedEntityIds
    {
        get;
    }

    /// <summary>Gets immutable snapshots of the observing player's running orders.</summary>
    public IReadOnlyList<AiProductionOrderObservation> OwnOrders
    {
        get;
    }

    /// <summary>Gets immutable snapshots of the observing player's living mobile units.</summary>
    public IReadOnlyList<AiMobileObservation> OwnUnitObservations
    {
        get;
    }

    /// <summary>Gets immutable snapshots of the observing player's living structures.</summary>
    public IReadOnlyList<AiStructureObservation> OwnStructureObservations
    {
        get;
    }

    /// <summary>Gets immutable snapshots of living allied mobile units.</summary>
    public IReadOnlyList<AiMobileObservation> AlliedUnitObservations
    {
        get;
    }

    /// <summary>Gets immutable snapshots of living allied structures.</summary>
    public IReadOnlyList<AiStructureObservation> AlliedStructureObservations
    {
        get;
    }

    /// <summary>Gets immutable snapshots of currently visible enemy mobile units.</summary>
    public IReadOnlyList<AiMobileObservation> VisibleEnemyUnitObservations
    {
        get;
    }

    /// <summary>Gets immutable snapshots of currently visible enemy structures.</summary>
    public IReadOnlyList<AiStructureObservation> VisibleEnemyStructureObservations
    {
        get;
    }

    /// <summary>Gets immutable snapshots of currently visible oil sources.</summary>
    public IReadOnlyList<AiOilPatchObservation> VisibleOilPatchObservations
    {
        get;
    }

    /// <summary>Gets prototype designs stored in the observing player's current factories.</summary>
    public IReadOnlyList<AiPrototypeDesignObservation> OwnPrototypeDesigns
    {
        get;
    }

    /// <summary>Gets the products allowed to appear in this player's sidebar at this decision.</summary>
    public IReadOnlyList<ProductionDefinition> VisibleProducts
    {
        get
        {
            _decisionScope.EnsureActive();
            return _visibleProducts ??= Array.AsReadOnly(
                _availability.GetVisibleProducts(_player).ToArray());
        }
    }

    /// <summary>
    /// Gets whether two participants are currently allied with each other.
    /// </summary>
    /// <remarks>
    /// Alliances are public: every player sees in the sidebar who is allied with whom. A player is
    /// allied with itself, which keeps a comparison of one owner with itself friendly.
    /// </remarks>
    /// <param name="firstPlayerId">The first participant.</param>
    /// <param name="secondPlayerId">The second participant.</param>
    /// <returns>Whether both have declared an alliance with each other or are the same player.</returns>
    public bool AreAllied(int firstPlayerId, int secondPlayerId)
    {
        _decisionScope.EnsureActive();
        return _state.Match.AreAllied(firstPlayerId, secondPlayerId);
    }

    /// <summary>Creates a detached snapshot of map information available to this player.</summary>
    /// <param name="ignoreFogOfWar">
    /// Whether to include hidden map entities and treat every tile as visible.
    /// </param>
    /// <returns>An immutable snapshot which may be retained after this decision.</returns>
    /// <remarks>
    /// The default preserves the ordinary player perspective. Passing <see langword="true"/>
    /// deliberately grants omniscient map knowledge without exposing mutable gameplay objects.
    /// Enemy observations never include their private orders in either mode.
    /// </remarks>
    public AiMapSnapshot CreateMapSnapshot(bool ignoreFogOfWar = false)
    {
        _decisionScope.EnsureActive();
        if (!ignoreFogOfWar)
        {
            return new AiMapSnapshot(
                MapView,
                OwnUnitObservations
                    .Concat(AlliedUnitObservations)
                    .Concat(VisibleEnemyUnitObservations)
                    .Where(unit => unit.ContainerEntityId is null),
                OwnStructureObservations
                    .Concat(AlliedStructureObservations)
                    .Concat(VisibleEnemyStructureObservations),
                VisibleOilPatchObservations,
                _state.Map.Entities
                    .OfType<TechBunker>()
                    .Where(bunker => _state.FogOfWar.IsEntityVisible(
                        PlayerId,
                        bunker,
                        _state.Match))
                    .Select(CreateObservation),
                ignoresFogOfWar: false);
        }

        var mobileUnits = new List<AiMobileObservation>();
        var structures = new List<AiStructureObservation>();
        var oilPatches = new List<AiOilPatchObservation>();
        var techBunkers = new List<AiTechBunkerObservation>();
        foreach (GameEntity entity in _state.Map.Entities)
        {
            if (entity is OilPatch oilPatch)
            {
                oilPatches.Add(CreateObservation(oilPatch));
                continue;
            }

            if (entity is TechBunker techBunker)
            {
                techBunkers.Add(CreateObservation(techBunker));
                continue;
            }

            if (entity is not DamageableEntity { IsDestroyed: false } damageable)
            {
                continue;
            }

            AiPlayerRelationship relationship = GetRelationship(
                _state,
                PlayerId,
                damageable.OwnerId);
            switch (damageable)
            {
                case MobileEntity { IsLoaded: false } unit:
                    mobileUnits.Add(CreateObservation(
                        unit,
                        relationship,
                        includePrivateState: relationship != AiPlayerRelationship.Enemy));
                    break;
                case StructureEntity structure:
                    structures.Add(CreateObservation(
                        structure,
                        relationship,
                        includePrivateState: relationship != AiPlayerRelationship.Enemy));
                    break;
            }
        }

        return new AiMapSnapshot(
            new AiMapView(_state.Map, _state.FogOfWar, PlayerId, ignoreFogOfWar: true),
            mobileUnits,
            structures,
            oilPatches,
            techBunkers,
            ignoresFogOfWar: true);
    }

    /// <summary>Creates spatial queries for this decision, optionally without fog-of-war limits.</summary>
    /// <param name="ignoreFogOfWar">
    /// Whether every tile counts as explored and every map entity as known.
    /// </param>
    /// <returns>The regular <see cref="Spatial"/> queries or an omniscient variant.</returns>
    /// <remarks>
    /// Like <see cref="CreateMapSnapshot"/>, passing <see langword="true"/> deliberately grants
    /// omniscient map knowledge. The returned queries are valid only during this decision. The state does not change
    /// during a decision, so every call of one decision returns the same omniscient instance with its cached anchors.
    /// </remarks>
    public AiSpatialQueries CreateSpatialQueries(bool ignoreFogOfWar = false)
    {
        _decisionScope.EnsureActive();
        return ignoreFogOfWar
            ? _omniscientSpatial ??= new AiSpatialQueries(
                _state,
                PlayerId,
                new AiMapView(_state.Map, _state.FogOfWar, PlayerId, ignoreFogOfWar: true),
                _decisionScope,
                ignoreFogOfWar: true)
            : Spatial;
    }

    /// <summary>
    /// Collects the situation of one decision.
    /// </summary>
    /// <param name="state">The current authoritative host state.</param>
    /// <param name="player">The observing player's economy state.</param>
    /// <param name="decisionScope">The synchronous decision lifetime.</param>
    /// <param name="decisions">The optional decision log; a disabled log is used when omitted.</param>
    internal AiWorldView(
        LockstepGameState state,
        PlayerProductionState player,
        AiDecisionScope decisionScope,
        AiDecisionLog? decisions = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(decisionScope);
        _state = state;
        _player = player;
        _availability = new ProductionAvailabilityService(state.Map);
        _decisionScope = decisionScope;
        PlayerId = player.PlayerId;
        Faction = player.Faction;
        Resources = player.Resources;
        CurrentTick = state.CurrentTick;
        Decisions = decisions ?? AiDecisionLog.Disabled;
        VictoryMode = state.Match.VictoryMode;
        FogOfWarMode = state.FogOfWar.Mode;
        MaximumTechnologyLevel = player.MaximumTechnologyLevel;
        Kills = player.Kills;
        Losses = player.Losses;
        ObservedDestroyedEntityIds = System.Collections.Frozen.FrozenSet.ToFrozenSet(
            state.DestructionKnowledge.ByPlayer.GetValueOrDefault(PlayerId) ?? []);
        MapView = new AiMapView(state.Map, state.FogOfWar, player.PlayerId);
        Spatial = new AiSpatialQueries(state, player.PlayerId, MapView, decisionScope);
        Transport = new AiTransportQueries(state.Map, player.PlayerId, decisionScope);
        Players = Array.AsReadOnly(state.Match.Players.Values
            .OrderBy(matchPlayer => matchPlayer.PlayerId)
            .Select(matchPlayer =>
            {
                PlayerProductionState production = state.Production.Players[matchPlayer.PlayerId];
                bool isOther = matchPlayer.PlayerId != player.PlayerId;
                return new AiPlayerObservation(
                    matchPlayer.PlayerId,
                    matchPlayer.TeamId,
                    production.Faction,
                    GetRelationship(state, player.PlayerId, matchPlayer.PlayerId),
                    matchPlayer.IsEliminated,
                    isOther && state.Match.HasDeclaredAlliance(matchPlayer.PlayerId, player.PlayerId),
                    isOther && state.Match.HasDeclaredAlliance(player.PlayerId, matchPlayer.PlayerId),
                    isOther && state.Match.CanFormAlliance(player.PlayerId, matchPlayer.PlayerId));
            })
            .ToArray());

        var ownUnitObservations = new List<AiMobileObservation>();
        var ownStructureObservations = new List<AiStructureObservation>();
        var alliedUnitObservations = new List<AiMobileObservation>();
        var alliedStructureObservations = new List<AiStructureObservation>();
        var visibleEnemyUnitObservations = new List<AiMobileObservation>();
        var visibleEnemyStructureObservations = new List<AiStructureObservation>();
        var visibleOilPatchObservations = new List<AiOilPatchObservation>();
        foreach (GameEntity entity in state.Map.Entities)
        {
            if (entity is OilPatch visibleOilPatch &&
                state.FogOfWar.IsEntityCurrentlyVisible(
                    player.PlayerId,
                    visibleOilPatch,
                    state.Match))
            {
                visibleOilPatchObservations.Add(CreateObservation(visibleOilPatch));
            }

            if (entity is not DamageableEntity { IsDestroyed: false } damageable ||
                damageable is not (MobileEntity or StructureEntity))
            {
                continue;
            }

            if (damageable.OwnerId == player.PlayerId)
            {
                switch (damageable)
                {
                    case MobileEntity unit:
                        ownUnitObservations.Add(CreateObservation(unit, AiPlayerRelationship.Own));
                        break;
                    case StructureEntity structure:
                        ownStructureObservations.Add(CreateObservation(
                            structure,
                            AiPlayerRelationship.Own));
                        break;
                }

                continue;
            }

            AiPlayerRelationship relationship = GetRelationship(
                state,
                player.PlayerId,
                damageable.OwnerId);
            if (relationship == AiPlayerRelationship.Allied)
            {
                switch (damageable)
                {
                    case MobileEntity unit:
                        alliedUnitObservations.Add(CreateObservation(unit, relationship));
                        break;
                    case StructureEntity structure:
                        alliedStructureObservations.Add(CreateObservation(structure, relationship));
                        break;
                }

                continue;
            }

            if (relationship == AiPlayerRelationship.Enemy &&
                damageable is not MobileEntity { IsLoaded: true } &&
                state.FogOfWar.IsEntityVisible(player.PlayerId, damageable, state.Match))
            {
                switch (damageable)
                {
                    case MobileEntity unit:
                        visibleEnemyUnitObservations.Add(CreateObservation(
                            unit,
                            relationship,
                            includePrivateState: false));
                        break;
                    case StructureEntity structure:
                        visibleEnemyStructureObservations.Add(CreateObservation(
                            structure,
                            relationship,
                            includePrivateState: false));
                        break;
                }
            }
        }

        OwnOrders = Array.AsReadOnly(state.Production.Orders
            .Where(order => order.PlayerId == player.PlayerId)
            .Select(CreateObservation)
            .ToArray());
        OwnUnitObservations = ownUnitObservations.AsReadOnly();
        OwnStructureObservations = ownStructureObservations.AsReadOnly();
        AlliedUnitObservations = alliedUnitObservations.AsReadOnly();
        AlliedStructureObservations = alliedStructureObservations.AsReadOnly();
        VisibleEnemyUnitObservations = visibleEnemyUnitObservations.AsReadOnly();
        VisibleEnemyStructureObservations = visibleEnemyStructureObservations.AsReadOnly();
        VisibleOilPatchObservations = visibleOilPatchObservations.AsReadOnly();
        OwnPrototypeDesigns = Array.AsReadOnly(ownStructureObservations
            .SelectMany(
                structure => state.Production.PrototypeDesigns.GetDesigns(structure.Id),
                (structure, design) => new AiPrototypeDesignObservation(
                    structure.Id,
                    design.SlotIndex,
                    design.Configuration))
            .ToArray());
    }

    /// <summary>
    /// Evaluates why one product is visible, startable, or blocked.
    /// </summary>
    /// <remarks>
    /// The block reason is what lets a computer player derive prerequisites from the game instead
    /// of carrying a technology tree of its own: a missing producer, a missing upgrade, and a
    /// technology cap are three different situations calling for three different plans.
    /// </remarks>
    /// <param name="productDefinitionId">The requested production definition.</param>
    /// <param name="producerId">An optional concrete producer, or the best one when omitted.</param>
    /// <returns>
    /// The visibility, startability, and the first rule preventing either. An identifier no catalog
    /// knows reports <see cref="ProductionBlockReason.WrongFaction"/> rather than throwing, because
    /// a computer player works from derived candidate lists.
    /// </returns>
    public ProductionAvailability Evaluate(int productDefinitionId, Guid? producerId = null)
    {
        _decisionScope.EnsureActive();
        return ProductionDefinitionCatalog.TryGet(
            productDefinitionId,
            out ProductionDefinition? product)
            ? _availability.Evaluate(_player, product, producerId)
            : new ProductionAvailability(false, false, ProductionBlockReason.WrongFaction);
    }

    /// <summary>Gets what the observing player really pays for something of this catalog price.</summary>
    /// <remarks>
    /// A computer player's skill level scales its production, so a plan that uses catalog prices misjudges what it can
    /// afford. A running order already reports the scaled price.
    /// </remarks>
    /// <param name="baseCost">The price from a production catalog.</param>
    /// <returns>The price the game charges this player, rounded as the game rounds it.</returns>
    public int GetProductionCost(int baseCost)
    {
        _decisionScope.EnsureActive();
        return _player.GetProductionCost(baseCost);
    }

    /// <summary>Gets how long the observing player really produces something of this catalog duration.</summary>
    /// <param name="baseTimeSeconds">The duration from a production catalog, in seconds.</param>
    /// <returns>The duration the game applies to this player, rounded as the game rounds it.</returns>
    public int GetProductionTimeSeconds(int baseTimeSeconds)
    {
        _decisionScope.EnsureActive();
        return _player.GetProductionTimeSeconds(baseTimeSeconds);
    }

    /// <summary>
    /// Determines whether one product can be started right now.
    /// </summary>
    /// <param name="productDefinitionId">The requested production definition.</param>
    /// <param name="producerId">An optional concrete producer, or the best one when omitted.</param>
    /// <returns>Whether the product exists, is unlocked, and has an eligible producer.</returns>
    public bool CanStart(int productDefinitionId, Guid? producerId = null) =>
        Evaluate(productDefinitionId, producerId).CanStart;

    /// <summary>Evaluates why a modular prototype design can or cannot be saved.</summary>
    /// <param name="factoryEntityId">The owned vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The proposed immutable design.</param>
    /// <returns>The first rule preventing the save, or a successful status.</returns>
    public PrototypeDesignSaveStatus EvaluatePrototypeDesign(
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration)
    {
        _decisionScope.EnsureActive();
        return _state.Production.EvaluatePrototypeDesign(
            PlayerId,
            factoryEntityId,
            designSlotIndex,
            configuration);
    }

    /// <summary>Determines whether a modular prototype design can be saved now.</summary>
    /// <param name="factoryEntityId">The owned vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The proposed immutable design.</param>
    /// <returns>Whether the design can be saved in the requested slot.</returns>
    public bool CanSavePrototypeDesign(
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration) =>
        EvaluatePrototypeDesign(factoryEntityId, designSlotIndex, configuration) ==
        PrototypeDesignSaveStatus.CanSave;

    /// <summary>
    /// Evaluates whether one owned building may be upgraded through one owned research building.
    /// </summary>
    /// <remarks>
    /// This is the upgrade half of the planning oracle <see cref="Evaluate"/> opens for products,
    /// and a plan that reaches a product through <see cref="ProductionBlockReason.UpgradeRequired"/>
    /// needs both halves. Reconstructing the rule from <see cref="OwnOrders"/> and
    /// <see cref="MaximumTechnologyLevel"/> gets its ordinary conditions right and its last one
    /// wrong: a paused faction-wide weapons upgrade still blocks a second one on another
    /// building, which is invisible in a bot's own code and shows up only as a rejected command.
    /// </remarks>
    /// <param name="researchBuildingId">The owned operational research building.</param>
    /// <param name="targetBuildingId">The owned operational building to upgrade.</param>
    /// <returns>
    /// Whether the upgrade may start now and the first rule preventing it. An identifier this
    /// player does not own reports a blocked result rather than throwing, because a computer
    /// player works from derived candidate lists.
    /// </returns>
    public BuildingUpgradeAvailability EvaluateUpgrade(
        Guid researchBuildingId,
        Guid targetBuildingId)
    {
        _decisionScope.EnsureActive();
        return BuildingUpgradePolicy.Evaluate(
            _state.Map,
            _state.Production.Orders,
            _player,
            researchBuildingId,
            targetBuildingId);
    }

    /// <summary>
    /// Finds every owned structure that may currently start one product.
    /// </summary>
    /// <remarks>
    /// Eligibility is more than a matching definition: the structure has to be operational and to
    /// have reached the product's required upgrade level, and for a faction-wide weapons building
    /// that level lives in the player's state rather than on the building. Answering it here keeps
    /// every computer player from re-deriving the same rule and getting that last part wrong.
    /// The result is ordered by identifier, so picking the first one is a stable choice.
    /// </remarks>
    /// <param name="productDefinitionId">The requested production definition.</param>
    /// <returns>The eligible producers ordered by identifier, empty when there is none.</returns>
    public IReadOnlyList<AiStructureObservation> FindProducers(int productDefinitionId)
    {
        if (!ProductionDefinitionCatalog.TryGet(
            productDefinitionId,
            out ProductionDefinition? product))
        {
            return [];
        }

        return Array.AsReadOnly(OwnStructureObservations
            .Where(structure =>
                structure.DefinitionId == product.ProducerDefinitionId &&
                structure.State == StructureState.Operational &&
                structure.UpgradeLevel >= product.RequiredUpgradeLevel)
            .OrderBy(structure => structure.Id)
            .ToArray());
    }

    /// <summary>
    /// Determines whether the observing player and another owner are hostile to each other.
    /// </summary>
    /// <param name="ownerId">The other owner identifier.</param>
    /// <returns>Whether the owner is a participating, non-allied player.</returns>
    public bool IsEnemy(int ownerId) =>
        GetRelationship(ownerId) == AiPlayerRelationship.Enemy;

    /// <summary>
    /// Gets how one entity owner or participant relates to the observing player.
    /// </summary>
    /// <param name="ownerId">The owner or player identifier.</param>
    /// <returns>The relationship, including neutral for owners outside the match.</returns>
    public AiPlayerRelationship GetRelationship(int ownerId) =>
        Players.FirstOrDefault(player => player.PlayerId == ownerId)?.Relationship ??
        AiPlayerRelationship.Neutral;

    /// <summary>Creates an immutable mobile observation.</summary>
    /// <param name="unit">The live entity to copy.</param>
    /// <param name="relationship">The owner relationship.</param>
    /// <returns>The copied observation.</returns>
    private AiMobileObservation CreateObservation(
        MobileEntity unit,
        AiPlayerRelationship relationship,
        bool includePrivateState = true)
    {
        ProductionProductKind kind = UnitDefinitionCatalog.TryGet(
            unit.DefinitionId,
            out UnitDefinition? definition)
            ? definition.Kind
            : unit switch
            {
                Infantry => ProductionProductKind.Infantry,
                Vehicle => ProductionProductKind.Vehicle,
                Aircraft => ProductionProductKind.Aircraft,
                _ => throw new InvalidOperationException("The mobile entity kind is unknown."),
            };
        return new AiMobileObservation(
            unit.Id,
            unit.OwnerId,
            relationship,
            unit.DefinitionId,
            kind,
            unit.Position,
            unit.HitPoints,
            unit.MaximumHitPoints,
            includePrivateState ? unit.Destination : unit.Position,
            includePrivateState && unit.IsLeavingProducer,
            includePrivateState && unit.IsPreparingSuicide,
            includePrivateState ? unit.PendingActionKind : null,
            includePrivateState ? unit.TargetEntityId : null,
            includePrivateState ? unit.AttackGroundPosition : null,
            includePrivateState ? unit.RouteWaypoints : [],
            includePrivateState ? unit.RoutePathId : 0,
            includePrivateState ? unit.ContainerEntityId : null,
            includePrivateState && unit.IsUnloadRequested,
            unit is Vehicle { IsTanker: true },
            includePrivateState && unit is Vehicle tanker ? tanker.TankerTargetEntityId : null,
            includePrivateState && unit is Vehicle { IsTanker: true } tankerState
                ? tankerState.TankerState
                : null,
            includePrivateState && unit is Vehicle { IsTanker: true } tankerMode
                ? tankerMode.TankerControlMode
                : null,
            includePrivateState && unit is Vehicle { IsTanker: true } tankerOilRoute
                ? tankerOilRoute.AutomaticOilExtractorId
                : null,
            includePrivateState && unit is Vehicle { IsTanker: true } tankerPowerRoute
                ? tankerPowerRoute.AutomaticPowerStationId
                : null,
            includePrivateState && unit is Vehicle repairVehicle
                ? repairVehicle.RepairBayState
                : RepairBayState.None,
            includePrivateState && unit is Vehicle repairTarget
                ? repairTarget.RepairBayEntityId
                : null,
            unit.BlockedMovementTicks,
            unit.ArmorUpgradeLevel,
            unit.PrototypeConfigurationWord,
            unit.VeteranRank,
            GetArmorPercent(unit),
            unit is Aircraft aircraft ? aircraft.FlightState : null,
            includePrivateState && unit is Vehicle oilTanker ? oilTanker.TankContent : 0,
            includePrivateState ? unit.AttackCooldownTicks : 0,
            includePrivateState ? unit.SecondaryAttackCooldownTicks : 0,
            includePrivateState ? unit.FiringTicks : 0,
            includePrivateState ? unit.ActivationTick : null,
            includePrivateState && unit.WakeOnEnemySight,
            includePrivateState && unit is Aircraft { Sortie.Unavailable: true });
    }

    /// <summary>Creates an immutable structure observation.</summary>
    /// <param name="structure">The live entity to copy.</param>
    /// <param name="relationship">The owner relationship.</param>
    /// <returns>The copied observation.</returns>
    private AiStructureObservation CreateObservation(
        StructureEntity structure,
        AiPlayerRelationship relationship,
        bool includePrivateState = true) =>
        new(
            structure.Id,
            structure.OwnerId,
            relationship,
            structure.DefinitionId,
            structure.Position,
            structure.HitPoints,
            structure.MaximumHitPoints,
            structure.State,
            structure.ConstructionProgress,
            structure.IsActive,
            structure is Building building ? building.UpgradeLevel : 0,
            includePrivateState && structure is Building rallyBuilding
                ? rallyBuilding.RallyPoint
                : null,
            includePrivateState && structure is Tower tower ? tower.TargetEntityId : null,
            structure.VeteranRank,
            GetArmorPercent(structure),
            includePrivateState && structure is Building oilBuilding ? oilBuilding.OilContent : 0,
            includePrivateState ? structure.RepairOperations.Count : 0,
            includePrivateState ? structure.AttackCooldownTicks : 0,
            includePrivateState ? structure.SecondaryAttackCooldownTicks : 0,
            includePrivateState ? structure.FiringTicks : 0);

    /// <summary>Resolves the damage reduction one entity currently benefits from.</summary>
    /// <remarks>
    /// Armor composes a definition value, the armor upgrade a unit was produced with, and a
    /// temporary bonus. Only the first is derivable from a catalog, so the observation carries the
    /// resolved number instead of asking every computer player to reassemble it.
    /// </remarks>
    /// <param name="entity">The observed unit or structure.</param>
    /// <returns>The reduction from zero through one hundred, or zero without a combat definition.</returns>
    private int GetArmorPercent(DamageableEntity entity) =>
        CombatLoadoutResolver.TryResolve(entity, out CombatDefinition? definition)
            ? DamageResolver.GetArmorPercent(_state.CombatBalance, entity, definition)
            : 0;

    /// <summary>Creates an immutable production-order observation.</summary>
    /// <param name="order">The live order to copy.</param>
    /// <returns>The copied observation.</returns>
    private static AiProductionOrderObservation CreateObservation(ProductionOrder order) =>
        new(
            order.Id,
            order.ProducerEntityId,
            order.Kind,
            order.DefinitionId,
            order.PrototypeConfigurationWord,
            order.TargetEntityId,
            order.TotalCost,
            order.RemainingCost,
            order.RemainingCount,
            order.CompletedCount,
            order.IsPaused);

    /// <summary>Creates an immutable oil-source observation.</summary>
    /// <param name="oilPatch">The live source to copy.</param>
    /// <returns>The copied observation.</returns>
    private static AiOilPatchObservation CreateObservation(OilPatch oilPatch) =>
        new(
            oilPatch.Id,
            oilPatch.Position,
            oilPatch.OilContent,
            oilPatch.IsOilUnlimited,
            oilPatch.IsOccupied,
            oilPatch.IsBurning);

    /// <summary>Creates an immutable technology-bunker observation.</summary>
    /// <param name="techBunker">The live bunker to copy.</param>
    /// <returns>The copied observation.</returns>
    private static AiTechBunkerObservation CreateObservation(TechBunker techBunker) =>
        new(techBunker.Id, techBunker.Position, techBunker.SpriteId, techBunker.IsOpened);

    /// <summary>Gets one owner relationship from current match teams.</summary>
    /// <param name="state">The current state.</param>
    /// <param name="playerId">The observing player.</param>
    /// <param name="ownerId">The owner to classify.</param>
    /// <returns>The relationship to the observer.</returns>
    private static AiPlayerRelationship GetRelationship(
        LockstepGameState state,
        int playerId,
        int ownerId)
    {
        if (ownerId == playerId)
        {
            return AiPlayerRelationship.Own;
        }

        if (!state.Match.Players.ContainsKey(ownerId))
        {
            return AiPlayerRelationship.Neutral;
        }

        return state.Match.AreAllied(playerId, ownerId)
            ? AiPlayerRelationship.Allied
            : AiPlayerRelationship.Enemy;
    }

}
