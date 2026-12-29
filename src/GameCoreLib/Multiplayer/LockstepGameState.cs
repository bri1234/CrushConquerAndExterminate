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
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Economy;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Holds and advances the deterministic state used by the multiplayer vertical slice.
/// </summary>
public sealed partial class LockstepGameState
{
    /// <summary>Gets persistent, player-visible evidence of entity destruction.</summary>
    internal GameCoreLib.Ai.AiDestructionKnowledge DestructionKnowledge { get; } = new();
    private readonly FlowFieldRepository _flowFields = new();

    /// <summary>
    /// Gets the deterministic gameplay map used by production and produced entities.
    /// </summary>
    public GameMap Map
    {
        get; private set;
    }

    /// <summary>
    /// Gets the deterministic production economy attached to the state.
    /// </summary>
    public ProductionSystem Production
    {
        get; private set;
    }

    /// <summary>
    /// Gets deterministic team relationships and player elimination state.
    /// </summary>
    public MultiplayerMatchState Match
    {
        get; private set;
    }

    /// <summary>
    /// Gets deterministic explored terrain and current sight for every player.
    /// </summary>
    public FogOfWarState FogOfWar
    {
        get; private set;
    }

    /// <summary>
    /// Gets the most recently completed simulation tick.
    /// </summary>
    public int CurrentTick
    {
        get; private set;
    }

    /// <summary>
    /// Gets the deterministic random seed reserved for future simulation systems.
    /// </summary>
    public int RandomSeed
    {
        get;
    }

    /// <summary>
    /// Gets the armour and damage values every peer of this match computes with.
    /// </summary>
    /// <remarks>
    /// The host chooses the balance before the first tick. The start snapshot carries it to the
    /// clients, and saved games and the state hash include it, so peers can never disagree.
    /// </remarks>
    public CombatBalance CombatBalance => Map.CombatBalance;

    /// <summary>
    /// Gets whether deterministic debug gameplay commands are enabled for this match.
    /// </summary>
    public bool DebugMode
    {
        get;
    }

    /// <summary>
    /// Gets whether eligible group movement orders use shared deterministic flow fields.
    /// </summary>
    public bool FlowFieldsEnabled
    {
        get;
    }

    /// <summary>
    /// Gets or sets the optional receiver of transient simulation events.
    /// </summary>
    /// <remarks>
    /// This is a diagnostic hook only: the simulation never reads anything back from the sink,
    /// and the sink is neither saved nor hashed, so attaching one cannot change the match.
    /// </remarks>
    public ISimulationEventSink? EventSink
    {
        get; set;
    }

    /// <summary>
    /// Creates a state from validated snapshot values.
    /// </summary>
    /// <param name="currentTick">The most recently completed tick.</param>
    /// <param name="randomSeed">The deterministic random seed.</param>
    /// <param name="map">The deterministic gameplay map.</param>
    /// <param name="players">The active player production states.</param>
    /// <param name="match">The current team and elimination state.</param>
    /// <param name="buildingSpeedMultiplier">The building construction and upgrade speed.</param>
    /// <param name="debugMode">Whether deterministic debug gameplay commands are enabled.</param>
    /// <param name="flowFieldsEnabled">Whether eligible group moves use flow fields.</param>
    /// <param name="fogOfWarMode">The selected fog-of-war rule.</param>
    /// <param name="combatBalance">The armour and damage values of the match.</param>
    private LockstepGameState(
        int currentTick,
        int randomSeed,
        GameMap map,
        IEnumerable<PlayerProductionState> players,
        MultiplayerMatchState match,
        int buildingSpeedMultiplier,
        bool debugMode,
        bool flowFieldsEnabled,
        MultiplayerFogOfWarMode fogOfWarMode,
        CombatBalance combatBalance)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(currentTick);
        ArgumentNullException.ThrowIfNull(combatBalance);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(match);
        PlayerProductionState[] playerStates = players.ToArray();
        if (!playerStates.Select(player => player.PlayerId).Order()
            .SequenceEqual(match.Players.Keys.Order()))
        {
            throw new ArgumentException(
                "Production and match state must contain the same players.",
                nameof(match));
        }

        CurrentTick = currentTick;
        RandomSeed = randomSeed;
        DebugMode = debugMode;
        FlowFieldsEnabled = flowFieldsEnabled;
        Map = map;
        Match = match;
        FogOfWar = new FogOfWarState(
            fogOfWarMode,
            map.WidthInTiles,
            map.HeightInTiles,
            playerStates.Select(player => player.PlayerId));
        Map.AssignRandomSeed(randomSeed);
        Map.AssignCombatBalance(combatBalance);
        Production = new ProductionSystem(
            Map,
            playerStates,
            buildingSpeedMultiplier);
    }

    /// <summary>
    /// Creates an initial deterministic game state without map entities.
    /// </summary>
    /// <param name="playerCount">The number of players from one through eight.</param>
    /// <param name="randomSeed">The shared deterministic random seed.</param>
    /// <param name="buildingSpeedMultiplier">The building construction and upgrade speed.</param>
    /// <param name="debugMode">Whether deterministic debug gameplay commands are enabled.</param>
    /// <param name="flowFieldsEnabled">Whether eligible group moves use flow fields.</param>
    /// <param name="fogOfWarMode">The selected fog-of-war rule.</param>
    /// <returns>The initial game state.</returns>
    public static LockstepGameState CreateInitialState(
        int playerCount,
        int randomSeed,
        int buildingSpeedMultiplier = 1,
        bool debugMode = false,
        bool flowFieldsEnabled = true,
        MultiplayerFogOfWarMode fogOfWarMode = MultiplayerFogOfWarMode.Off)
    {
        if ((uint)(playerCount - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(playerCount));
        }

        return CreateInitialState(
            Enumerable.Range(1, playerCount),
            randomSeed,
            buildingSpeedMultiplier,
            debugMode,
            flowFieldsEnabled,
            fogOfWarMode);
    }

    /// <summary>
    /// Creates an initial deterministic game state for explicit player identifiers.
    /// </summary>
    /// <param name="playerIds">The unique player identifiers from one through eight.</param>
    /// <param name="randomSeed">The shared deterministic random seed.</param>
    /// <param name="buildingSpeedMultiplier">The building construction and upgrade speed.</param>
    /// <param name="debugMode">Whether deterministic debug gameplay commands are enabled.</param>
    /// <param name="flowFieldsEnabled">Whether eligible group moves use flow fields.</param>
    /// <param name="fogOfWarMode">The selected fog-of-war rule.</param>
    /// <returns>The initial game state.</returns>
    public static LockstepGameState CreateInitialState(
        IEnumerable<int> playerIds,
        int randomSeed,
        int buildingSpeedMultiplier = 1,
        bool debugMode = false,
        bool flowFieldsEnabled = true,
        MultiplayerFogOfWarMode fogOfWarMode = MultiplayerFogOfWarMode.Off)
    {
        ArgumentNullException.ThrowIfNull(playerIds);
        int[] identifiers = playerIds.Order().ToArray();
        if (identifiers.Length is < 1 or > GameRules.MaximumPlayerCount ||
            identifiers.Distinct().Count() != identifiers.Length ||
            identifiers.Any(playerId => (uint)(playerId - 1) >= GameRules.MaximumPlayerCount))
        {
            throw new ArgumentException(
                "Player identifiers must be unique values from one through eight.",
                nameof(playerIds));
        }

        PlayerProductionState[] players = identifiers
            .Select(playerId => new PlayerProductionState(
                playerId,
                GameSpriteFaction.Remnants,
                resources: 5000))
            .ToArray();
        return CreateInitialState(
            players,
            randomSeed,
            buildingSpeedMultiplier,
            debugMode,
            flowFieldsEnabled,
            fogOfWarMode);
    }

    /// <summary>
    /// Creates an initial deterministic game state with explicit player economy states.
    /// </summary>
    /// <param name="players">The unique active player production states.</param>
    /// <param name="randomSeed">The shared deterministic random seed.</param>
    /// <param name="buildingSpeedMultiplier">The building construction and upgrade speed.</param>
    /// <param name="debugMode">Whether deterministic debug gameplay commands are enabled.</param>
    /// <param name="flowFieldsEnabled">Whether eligible group moves use flow fields.</param>
    /// <param name="fogOfWarMode">The selected fog-of-war rule.</param>
    /// <returns>The initialized game state.</returns>
    public static LockstepGameState CreateInitialState(
        IEnumerable<PlayerProductionState> players,
        int randomSeed,
        int buildingSpeedMultiplier = 1,
        bool debugMode = false,
        bool flowFieldsEnabled = true,
        MultiplayerFogOfWarMode fogOfWarMode = MultiplayerFogOfWarMode.Off)
    {
        ArgumentNullException.ThrowIfNull(players);
        PlayerProductionState[] states = players.OrderBy(player => player.PlayerId).ToArray();
        if (states.Length is < 1 or > GameRules.MaximumPlayerCount ||
            states.Select(player => player.PlayerId).Distinct().Count() != states.Length)
        {
            throw new ArgumentException("Player production states must use unique identifiers.", nameof(players));
        }

        return new LockstepGameState(
            0,
            randomSeed,
            new GameMap(64, 64),
            states,
            new MultiplayerMatchState(
                states.ToDictionary(player => player.PlayerId, player => player.PlayerId),
                MultiplayerVictoryMode.DeathMatch),
            buildingSpeedMultiplier,
            debugMode,
            flowFieldsEnabled,
            fogOfWarMode,
            CombatBalance.Default);
    }

    /// <summary>
    /// Applies lobby teams and the selected victory rule before the first simulation tick.
    /// </summary>
    /// <param name="teamIds">The exact player-to-team mapping from the lobby.</param>
    /// <param name="victoryMode">The selected victory rule.</param>
    public void ConfigureMatch(
        IReadOnlyDictionary<int, int> teamIds,
        MultiplayerVictoryMode victoryMode)
    {
        ArgumentNullException.ThrowIfNull(teamIds);
        if (CurrentTick != 0)
        {
            throw new InvalidOperationException("Match rules cannot change after simulation starts.");
        }

        int[] playerIds = Production.Players.Keys.Order().ToArray();
        if (!playerIds.SequenceEqual(teamIds.Keys.Order()))
        {
            throw new ArgumentException(
                "The team mapping must cover every active player exactly once.",
                nameof(teamIds));
        }

        Match = new MultiplayerMatchState(teamIds, victoryMode);
        FogOfWar.Update(Map, Match);
    }

    /// <summary>
    /// Chooses the armour and damage values of the match before its first tick.
    /// </summary>
    /// <param name="combatBalance">The values every peer computes with.</param>
    /// <remarks>
    /// Only the host calls this. The clients receive the values with the start snapshot, so the
    /// balance cannot change once the match runs.
    /// </remarks>
    public void ConfigureCombatBalance(CombatBalance combatBalance)
    {
        ArgumentNullException.ThrowIfNull(combatBalance);
        if (CurrentTick != 0)
        {
            throw new InvalidOperationException("The combat balance cannot change once the match runs.");
        }

        Map.AssignCombatBalance(combatBalance);
    }

    /// <summary>
    /// Replaces the empty initial map with the selected deterministic gameplay map before production begins.
    /// </summary>
    /// <param name="map">The selected gameplay map shared by all peers.</param>
    public void AttachGameplayMap(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (Production.Orders.Count != 0)
        {
            throw new InvalidOperationException("A gameplay map cannot be replaced while production orders are active.");
        }

        PlayerProductionState[] players = Production.Players.Values.OrderBy(player => player.PlayerId).ToArray();
        CombatBalance combatBalance = CombatBalance;
        Map = map;
        Map.EnableNavigationCache();
        DestructionKnowledge.ByPlayer.Clear();
        Map.AssignRandomSeed(RandomSeed);
        Map.AssignCombatBalance(combatBalance);
        FogOfWar = new FogOfWarState(
            FogOfWar.Mode,
            map.WidthInTiles,
            map.HeightInTiles,
            players.Select(player => player.PlayerId));
        Production = new ProductionSystem(
            map,
            players,
            Production.BuildingSpeedMultiplier);
        _flowFields.Clear();
        FogOfWar.Update(Map, Match);
    }

    /// <summary>
    /// Moves a state restored from a snapshot onto the gameplay map of its level.
    /// </summary>
    /// <param name="gameplayMap">The loaded map of the level the match is played on.</param>
    /// <remarks>
    /// A restored state carries every entity, every production order, and the tick it stopped
    /// at, but its map came out of the snapshot and holds no terrain. Copying the terrain into
    /// it is not enough: the level keeps drawing its own map, so the match would appear empty
    /// while the simulation ran correctly on a map nobody sees. A fresh start has the level and
    /// the state share one map object, and this restores exactly that arrangement by moving the
    /// restored entities onto the level's map.
    ///
    /// The regular
    /// <see cref="AttachGameplayMap(GameMap, IReadOnlyDictionary{int, StartPosition}, MultiplayerOilDeposits)"/>
    /// cannot be used here: it discards production and creates every player's starting force,
    /// which would put a second army beside the one the save already holds.
    /// </remarks>
    public void AttachGameplayTerrain(GameMap gameplayMap)
    {
        ArgumentNullException.ThrowIfNull(gameplayMap);
        if (ReferenceEquals(gameplayMap, Map))
        {
            return;
        }

        if (gameplayMap.WidthInTiles != Map.WidthInTiles ||
            gameplayMap.HeightInTiles != Map.HeightInTiles)
        {
            throw new ArgumentException(
                $"The gameplay map measures {gameplayMap.WidthInTiles}x{gameplayMap.HeightInTiles} " +
                $"tiles, but the restored state measures {Map.WidthInTiles}x{Map.HeightInTiles} tiles.",
                nameof(gameplayMap));
        }

        // The seed has to be known before entities arrive, exactly as it is when a snapshot is
        // decoded: an entity without a stream of its own is seeded from it while it is added.
        gameplayMap.AssignRandomSeed(RandomSeed);
        gameplayMap.AssignCombatBalance(CombatBalance);
        gameplayMap.RemoveEntities(static _ => true);
        GameEntity[] restored = Map.Entities.ToArray();
        Map.RemoveEntities(static _ => true);
        foreach (GameEntity entity in restored)
        {
            gameplayMap.AddEntity(entity);
        }

        gameplayMap.HasHiddenBorder = Map.HasHiddenBorder;
        Map = gameplayMap;
        Production.RebindMap(gameplayMap);

        // Only now is the terrain final, so only now may navigation cache it, as on a fresh start.
        Map.EnableNavigationCache();

        // Navigation is derived from terrain, so anything cached before it arrived is wrong.
        _flowFields.Clear();
        FogOfWar.Update(Map, Match);
    }

    /// <summary>
    /// Attaches the selected gameplay map and creates every player's multiplayer starting force.
    /// </summary>
    /// <param name="map">The selected gameplay map shared by all peers.</param>
    /// <param name="startPositions">The assigned world position for every active player.</param>
    /// <param name="oilDeposits">The oil-source content rule selected for the match.</param>
    public void AttachGameplayMap(
        GameMap map,
        IReadOnlyDictionary<int, StartPosition> startPositions,
        MultiplayerOilDeposits oilDeposits = MultiplayerOilDeposits.Normal)
    {
        ArgumentNullException.ThrowIfNull(startPositions);
        (int oilContent, bool isOilUnlimited) = oilDeposits switch
        {
            MultiplayerOilDeposits.Low => (OilPatch.LowOilContent, false),
            MultiplayerOilDeposits.Normal => (OilPatch.NormalOilContent, false),
            MultiplayerOilDeposits.High => (OilPatch.MaximumOilContent, false),
            MultiplayerOilDeposits.Unlimited => (OilPatch.MaximumOilContent, true),
            _ => throw new ArgumentOutOfRangeException(nameof(oilDeposits)),
        };

        int[] playerIds = Production.Players.Keys.Order().ToArray();
        if (!playerIds.SequenceEqual(startPositions.Keys.Order()))
        {
            throw new ArgumentException(
                "The start-position assignments must cover every active player exactly once.",
                nameof(startPositions));
        }

        map.HasHiddenBorder = true;
        AttachGameplayMap(map);
        foreach (OilPatch oilPatch in map.Entities.OfType<OilPatch>())
        {
            oilPatch.RestoreOilState(oilContent, isOilUnlimited);
        }

        foreach (int playerId in playerIds)
        {
            CreateStartingForce(
                Production.Players[playerId],
                startPositions[playerId]);
        }

        FogOfWar.Update(Map, Match);
    }

    /// <summary>
    /// Creates a complete state from canonical map, player, and production snapshot values.
    /// </summary>
    /// <param name="currentTick">The latest completed simulation tick.</param>
    /// <param name="randomSeed">The deterministic random seed.</param>
    /// <param name="map">The restored gameplay map.</param>
    /// <param name="players">The restored player economy states.</param>
    /// <param name="match">The restored team and elimination state.</param>
    /// <param name="buildingSpeedMultiplier">The restored building construction and upgrade speed.</param>
    /// <param name="productionStepAccumulator">The restored production scheduler remainder.</param>
    /// <param name="orders">The restored production orders.</param>
    /// <param name="designs">The restored prototype designs and their factory slots.</param>
    /// <param name="debugMode">Whether deterministic debug gameplay commands are enabled.</param>
    /// <param name="flowFieldsEnabled">Whether eligible group moves use flow fields.</param>
    /// <param name="fogOfWar">The restored fog-of-war rule and explored terrain.</param>
    /// <param name="combatBalance">The restored armour and damage values, or the default ones.</param>
    /// <returns>The fully restored deterministic state.</returns>
    internal static LockstepGameState Restore(
        int currentTick,
        int randomSeed,
        GameMap map,
        IEnumerable<PlayerProductionState> players,
        MultiplayerMatchState match,
        int buildingSpeedMultiplier,
        int productionStepAccumulator,
        IEnumerable<ProductionOrder> orders,
        IEnumerable<(Guid FactoryEntityId, int SlotIndex, PrototypeConfiguration Configuration)> designs,
        bool debugMode = false,
        bool flowFieldsEnabled = true,
        FogOfWarState? fogOfWar = null,
        CombatBalance? combatBalance = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(designs);
        var state = new LockstepGameState(
            currentTick,
            randomSeed,
            map,
            players,
            match,
            buildingSpeedMultiplier,
            debugMode,
            flowFieldsEnabled,
            fogOfWar?.Mode ?? MultiplayerFogOfWarMode.Off,
            combatBalance ?? CombatBalance.Default);
        if (fogOfWar is not null)
        {
            if (fogOfWar.WidthInTiles != map.WidthInTiles ||
                fogOfWar.HeightInTiles != map.HeightInTiles ||
                !fogOfWar.Players.Keys.Order().SequenceEqual(match.Players.Keys.Order()))
            {
                throw new ArgumentException("The restored fog-of-war state does not match the game state.", nameof(fogOfWar));
            }

            state.FogOfWar = fogOfWar;
            state.FogOfWar.Update(map, match);
        }
        state.Production.RestoreProductionStepAccumulator(productionStepAccumulator);
        foreach (ProductionOrder order in orders)
        {
            state.Production.RestoreOrder(order);
        }

        foreach ((Guid factoryEntityId, int slotIndex, PrototypeConfiguration configuration) in designs)
        {
            state.Production.RestorePrototypeDesign(factoryEntityId, slotIndex, configuration);
        }

        return state;
    }

    /// <summary>Checks whether a selected mobile unit or tower can receive a stop command.</summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="unitId">The selected entity identifier.</param>
    /// <returns>Whether the player owns the entity and can stop it.</returns>
    public bool CanStopUnit(int playerId, Guid unitId) =>
        Map.TryGetEntity(unitId, out GameEntity? entity) &&
        entity.OwnerId == playerId &&
        entity switch
        {
            Tower tower => tower.State == StructureState.Operational && !tower.IsDestroyed,
            Vehicle { IsDockingAtStructure: true } => false,
            MobileEntity unit => !unit.IsDormant,
            _ => false,
        };

    /// <summary>
    /// Determines whether a player command is valid for the current state.
    /// </summary>
    /// <param name="command">The command to validate.</param>
    /// <returns><see langword="true"/> when the player owns the referenced unit.</returns>
    public bool IsCommandValid(GameCommand command)
    {
        if (command.PlayerId <= 0 ||
            (command.UnitId == Guid.Empty &&
             command.Kind is not (
                 GameCommandKind.DebugUpgradeAllBuildings or
                 GameCommandKind.DeclareAlliance or
                 GameCommandKind.EndAlliance)) ||
            !Enum.IsDefined(command.Kind))
        {
            return false;
        }

        if (Match.IsEliminated(command.PlayerId))
        {
            return false;
        }

        bool isPrototypeCommand = command.Kind is
            GameCommandKind.SavePrototypeDesign or
            GameCommandKind.StartPrototypeProduct or
            GameCommandKind.DecreasePrototypeQuantity;
        if (!isPrototypeCommand &&
            (command.PrototypeDesignSlot != -1 || command.PrototypeConfigurationWord != 0))
        {
            return false;
        }

        // Two kinds carry a group in that field: a move names its flow-field group, a route
        // order names the route its units share. Every other kind must leave it empty.
        bool isGroupCommand = command.Kind is
            GameCommandKind.Move or
            GameCommandKind.AppendRouteWaypoint;
        if (!isGroupCommand && command.MovementGroupId != 0)
        {
            return false;
        }

        if (command.Kind != GameCommandKind.ActivateUnit &&
            Map.TryGetEntity(command.UnitId, out GameEntity? actingEntity) &&
            actingEntity is MobileEntity { IsDormant: true })
        {
            return false;
        }

        return command.Kind switch
        {
            GameCommandKind.ActivateUnit =>
                Map.TryGetEntity(command.UnitId, out GameEntity? dormantEntity) &&
                dormantEntity is MobileEntity { IsDormant: true, IsDestroyed: false } dormantUnit &&
                dormantUnit.OwnerId == command.PlayerId &&
                command.TargetEntityId is null && command.DefinitionId == 0 &&
                command.Quantity == 0 && command.Destination == FixedVector2.Zero,
            GameCommandKind.Move =>
                Map.TryGetEntity(command.UnitId, out GameEntity? moveEntity) &&
                moveEntity is MobileEntity moveUnit &&
                moveUnit.OwnerId == command.PlayerId,
            GameCommandKind.StartProduct => IsStartProductCommandValid(command),
            GameCommandKind.RebuildHeadquarters => IsRebuildHeadquartersCommandValid(command),
            GameCommandKind.CancelProduction => Production.Orders.Any(order =>
                order.Id == command.UnitId && order.PlayerId == command.PlayerId),
            GameCommandKind.StartBuildingUpgrade => IsStartUpgradeCommandValid(command),
            GameCommandKind.DeployOilExtractor => IsOilExtractorDeploymentCommandValid(command),
            GameCommandKind.DeployHeadquarters => IsHeadquartersDeploymentCommandValid(command),
            GameCommandKind.RecycleBuilding => IsBuildingRecyclingCommandValid(command),
            GameCommandKind.StopMovement => CanStopUnit(command.PlayerId, command.UnitId),
            GameCommandKind.PauseBuildingUpgrade =>
                IsPauseBuildingUpgradeCommandValid(command),
            GameCommandKind.AssignTankerTarget => IsTankerTargetCommandValid(command),
            GameCommandKind.DecreaseProductQuantity =>
                IsDecreaseProductQuantityCommandValid(command),
            GameCommandKind.SavePrototypeDesign =>
                IsSavePrototypeDesignCommandValid(command),
            GameCommandKind.StartPrototypeProduct =>
                IsStartPrototypeProductCommandValid(command),
            GameCommandKind.DecreasePrototypeQuantity =>
                IsDecreasePrototypeQuantityCommandValid(command),
            GameCommandKind.DebugSpawnUnit => IsDebugSpawnUnitCommandValid(command),
            GameCommandKind.DebugUpgradeAllBuildings =>
                IsDebugUpgradeAllBuildingsCommandValid(command),
            GameCommandKind.Attack => IsAttackCommandValid(command),
            GameCommandKind.SetProducerRallyPoint =>
                IsProducerRallyPointCommandValid(command),
            GameCommandKind.RepairBuilding => IsBuildingRepairCommandValid(command),
            GameCommandKind.RepairVehicle => IsRepairVehicleCommandValid(command),
            GameCommandKind.RepairUnit => IsUnitRepairCommandValid(command),
            GameCommandKind.EnterTransport => IsEnterTransportCommandValid(command),
            GameCommandKind.UnloadTransport => IsUnloadTransportCommandValid(command),
            GameCommandKind.AppendRouteWaypoint => IsAppendRouteWaypointCommandValid(command),
            GameCommandKind.DeclareAlliance or
            GameCommandKind.EndAlliance => IsAllianceCommandValid(command),
            _ => false,
        };
    }

    /// <summary>
    /// Applies an ordered command batch and advances exactly one simulation tick.
    /// </summary>
    /// <param name="tick">The tick that must directly follow the current tick.</param>
    /// <param name="commands">The commands assigned to the tick.</param>
    public void ApplyTick(int tick, IReadOnlyList<GameCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (tick != checked(CurrentTick + 1))
        {
            throw new InvalidOperationException(
                $"Expected simulation tick {CurrentTick + 1}, but received {tick}.");
        }

        // Bind each tick to the current state so map attachment and recovery cannot retain stale dependencies.
        var commandExecutor = new GameCommandExecutor(Map, Production, Match);
        SimulationEventReporter? events = EventSink is null ? null : new SimulationEventReporter(EventSink, tick);
        foreach (GameCommand command in commands
            .OrderBy(command => command.PlayerId)
            .ThenBy(command => command.Sequence))
        {
            bool isValid = IsCommandValid(command);
            if (isValid)
            {
                commandExecutor.ApplyCommand(command);
            }

            if (Match.Players.TryGetValue(command.PlayerId, out MultiplayerPlayerState? player))
            {
                player.ApplyCommandSequence(command.Sequence);
            }

            events?.CommandApplied(command, isValid);
        }

        new AircraftFlightSystem(Map).AdvanceTick();

        new CombatMovementController(Map, Match, FogOfWar).PrepareTick();

        new UnitMovementSystem(Map, FlowFieldsEnabled ? _flowFields : null, Match).AdvanceTick();

        // Movement changes both observers and targets. Rebuild sight before combat so automatic
        // targeting uses this tick's final positions instead of the preceding tick's positions.
        FogOfWar.Update(Map, Match);

        new BuildingRepairSystem(Map).AdvanceTick();
        new TechBunkerSystem(Map).AdvanceTick();

        // The auras of modular vehicles are rebuilt from scratch every tick and have to stand
        // before anything reads a damage or armour bonus from them.
        new PrototypeAuraSystem(Map).AdvanceTick();

        // The repair pass runs after movement so that it measures the distance to its target
        // from this tick's final positions, just like combat does.
        new PrototypeRepairSystem(Map).AdvanceTick();

        // A unit that reached a stop of its route this tick is sent on to the next one right
        // away, for the same reason: waiting a tick at every stop would show as a stutter.
        new UnitRouteSystem(Map).AdvanceTick();

        // Boarding follows for the same reason: a passenger that reached its transporter this
        // tick gets on immediately instead of standing next to it for one more tick.
        new TransportSystem(Map).AdvanceTick();

        // Combat runs after movement so that range and line of sight see the final positions
        // of this tick, and before production so that a structure destroyed now stops working.
        new CombatSystem(Map, Production.Players, Match, FogOfWar, RecordObservedDeath, events).AdvanceTick();

        Production.AdvanceTick();

        new OilExtractorDeploymentSystem(Map).AdvanceTick();

        // The fire runs after the deployment so that a rig raised this tick puts it out before
        // it can take another bite out of the source it now stands on.
        new OilFireSystem(Map, Production.Players, Match, RecordObservedDeath, events).AdvanceTick();

        new TankerSystem(Map, Production.Players, CurrentTick).AdvanceTick();

        // Both docking systems run here so they see the same state after movement and combat: a
        // vehicle damaged during this tick keeps that damage until the next repair tick.
        new RepairBaySystem(Map, CurrentTick).AdvanceTick();

        // Idle behaviour runs last of the unit systems so that it only ever sees a unit that
        // has really come to rest in this tick, and never interrupts an order given in it.
        new UnitIdleBehaviorSystem(Map, CurrentTick).AdvanceTick();

        Match.Evaluate(Map);

        FogOfWar.Update(Map, Match);

        // Destruction and recycling during this tick may leave other entities pointing at an
        // entity that is gone. Clearing those references here, on every peer and at the same
        // point of the tick, keeps the state consistent without changing the outcome: a holder
        // would drop the reference on its next idle tick anyway.
        EntityReferenceSanitizer.Sanitize(Map);

        CurrentTick = tick;
    }

    /// <summary>Records damage-confirmed deaths against current player sight without scanning all entities.</summary>
    private void RecordObservedDeath(DamageableEntity entity) => DestructionKnowledge.Record(this, entity);
}
