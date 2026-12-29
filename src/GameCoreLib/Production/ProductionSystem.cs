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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Production;

/// <summary>
/// Advances deterministic, incrementally paid building, unit, and upgrade production.
/// </summary>
public sealed class ProductionSystem
{
    /// <summary>
    /// The highest queue counter one producer can hold for a single unit product.
    /// </summary>
    public const int MaximumProductQueueCount = 99;

    /// <summary>
    /// The queue counter that stands for continuous production.
    /// </summary>
    public const int ContinuousProductionCount = 0x4650;

    /// <summary>Queue count remaining after a right click during continuous production.</summary>
    public const int ContinuousStepDownCount = 10;

    private const int OriginalProductionStepsPerSecond = ProductionTiming.StepsPerSecond;

    private GameMap _map;
    private BuildingSystem _buildingSystem;
    private ProductionAvailabilityService _availability;
    private readonly ProductionQueue _queue;
    private readonly PrototypeProductionService _prototypes;
    private readonly BuildingUpgradeService _upgrades;
    private ProductionCompletion _completion;

    /// <summary>The current map, including the replacement map after loading a save.</summary>
    internal GameMap Map => _map;

    private readonly Dictionary<int, PlayerProductionState> _players;
    private readonly List<ProductionOrder> _orders = [];
    private readonly IReadOnlyList<ProductionOrder> _readOnlyOrders;
    private int _productionStepAccumulator;

    /// <summary>Gets all active and paused orders in deterministic insertion order.</summary>
    public IReadOnlyList<ProductionOrder> Orders => _readOnlyOrders;

    /// <summary>Gets all mutable player economy states keyed by player identifier.</summary>
    public IReadOnlyDictionary<int, PlayerProductionState> Players => _players;

    /// <summary>Gets the prototype designs saved on the vehicle factories.</summary>
    public PrototypeDesignStore PrototypeDesigns { get; } = new();

    /// <summary>Gets the current rational 30-Hz scheduler remainder.</summary>
    public int ProductionStepAccumulator => _productionStepAccumulator;

    /// <summary>Gets the speed multiplier applied to building construction and building upgrades.</summary>
    public int BuildingSpeedMultiplier
    {
        get;
    }

    /// <summary>
    /// Creates a production system for one map and its complete player set.
    /// </summary>
    /// <param name="map">The map containing producers and construction sites.</param>
    /// <param name="players">The participating player economy states.</param>
    /// <param name="buildingSpeedMultiplier">
    /// The positive speed multiplier applied to directly placed building products and building upgrades.
    /// </param>
    public ProductionSystem(
        GameMap map,
        IEnumerable<PlayerProductionState> players,
        int buildingSpeedMultiplier = 1)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(buildingSpeedMultiplier);
        _map = map;
        _buildingSystem = new BuildingSystem(map);
        _availability = new ProductionAvailabilityService(map);
        _completion = new ProductionCompletion(this, _buildingSystem, new ProducedUnitDeployer(map));
        _players = players.ToDictionary(player => player.PlayerId);
        if (_players.Count == 0)
        {
            throw new ArgumentException("At least one player production state is required.", nameof(players));
        }

        BuildingSpeedMultiplier = buildingSpeedMultiplier;
        _readOnlyOrders = _orders.AsReadOnly();
        _queue = new ProductionQueue(_readOnlyOrders, order => CancelOrder(order, refund: true));
        _prototypes = new PrototypeProductionService(this, _queue);
        _upgrades = new BuildingUpgradeService(this, _orders);
    }

    /// <summary>
    /// Points this production economy at another map holding the same entities.
    /// </summary>
    /// <param name="map">The map the entities were moved to.</param>
    /// <remarks>
    /// Only a resumed save needs this. Its entities are moved onto the level's map so that the
    /// level and the state share one map again, and everything this class reads about producers
    /// and construction sites comes from there. The services below are stateless views of a
    /// map and are rebuilt with it; the orders, the players, and the scheduler remainder are not
    /// derived from the map and stay exactly as the save left them, which is why the economy is
    /// rebound instead of rebuilt.
    /// </remarks>
    internal void RebindMap(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _buildingSystem = new BuildingSystem(map);
        _availability = new ProductionAvailabilityService(map);
        _completion = new ProductionCompletion(this, _buildingSystem, new ProducedUnitDeployer(map));
    }

    /// <summary>
    /// Increases a unit queue counter or places a directly constructed building site.
    /// </summary>
    /// <param name="orderId">The deterministic order identifier of a newly created order.</param>
    /// <param name="playerId">The ordering player.</param>
    /// <param name="producerEntityId">The concrete production building.</param>
    /// <param name="productDefinitionId">The requested product definition.</param>
    /// <param name="quantity">The number of sequential unit copies.</param>
    /// <param name="placementPosition">The required position for a direct building.</param>
    /// <param name="constructionSiteId">The required deterministic site identifier for a direct building.</param>
    /// <returns>The new order, or the existing unit order whose queue counter grew.</returns>
    public ProductionOrder StartProduct(
        Guid orderId,
        int playerId,
        Guid producerEntityId,
        int productDefinitionId,
        int quantity = 1,
        FixedVector2? placementPosition = null,
        Guid? constructionSiteId = null)
    {
        ProductionDefinition definition = ProductionDefinitionCatalog.Get(productDefinitionId);
        if (definition.Kind == ProductionProductKind.Prototype)
        {
            throw new InvalidOperationException(
                $"Prototype chassis {productDefinitionId} can only be started from a saved design.");
        }

        return StartProductOrder(
            orderId,
            playerId,
            producerEntityId,
            definition,
            definition.Cost,
            definition.ProductionTimeSeconds,
            prototypeConfigurationWord: 0,
            quantity,
            placementPosition,
            constructionSiteId);
    }

    /// <summary>Starts paid headquarters reconstruction without an existing production building.</summary>
    /// <param name="orderId">The deterministic production-order identifier.</param>
    /// <param name="playerId">The player paying for reconstruction.</param>
    /// <param name="definitionId">The headquarters definition.</param>
    /// <param name="position">The reconstruction position.</param>
    /// <param name="constructionSiteId">The deterministic construction-site identifier.</param>
    /// <returns>The reconstruction order using its own site as producer.</returns>
    public ProductionOrder StartHeadquartersReconstruction(
        Guid orderId, int playerId, int definitionId, FixedVector2 position, Guid constructionSiteId)
    {
        PlayerProductionState player = GetPlayer(playerId);
        if (!HeadquartersReconstructionPolicy.CanStart(_map, player, definitionId, position))
        {
            throw new InvalidOperationException("The headquarters cannot be reconstructed here.");
        }

        ValidateNewOrderId(orderId);
        ProductionDefinition definition = ProductionDefinitionCatalog.Get(definitionId);
        int totalCost = player.GetProductionCost(definition.Cost);
        int productionTimeSeconds = player.GetProductionTimeSeconds(definition.ProductionTimeSeconds);
        _buildingSystem.StartHeadquartersReconstruction(constructionSiteId, definitionId, position, playerId);

        var order = new ProductionOrder(orderId, playerId, constructionSiteId, ProductionOrderKind.Product,
            definitionId, constructionSiteId, totalCost, productionTimeSeconds, 1);
        _orders.Add(order);
        return order;
    }

    /// <summary>
    /// Saves one prototype design on a numbered slot of a vehicle factory.
    /// </summary>
    /// <param name="playerId">The player owning the factory.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The design to save.</param>
    /// <remarks>
    /// A slot can be overwritten at any time. Replacing a design cancels its running order unless
    /// another slot of the same factory still holds the identical design.
    /// </remarks>
    public void SavePrototypeDesign(
        int playerId,
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration) =>
        _prototypes.SavePrototypeDesign(playerId, factoryEntityId, designSlotIndex, configuration);

    /// <summary>
    /// Starts one modular prototype from a saved design slot.
    /// </summary>
    /// <param name="orderId">The deterministic order identifier of a newly created order.</param>
    /// <param name="playerId">The ordering player.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="quantity">The number of sequential copies.</param>
    /// <returns>The new order, or the existing order of the same design whose counter grew.</returns>
    /// <remarks>
    /// Cost and production time are the sums the configurator charges, not the values of the
    /// chassis entity definition. Designs of the same chassis but different modules are separate
    /// products and never share a queue. A saved design stays buildable even after the player has
    /// lost the research that unlocked its weapon.
    /// </remarks>
    public ProductionOrder StartPrototypeProduct(
        Guid orderId,
        int playerId,
        Guid factoryEntityId,
        int designSlotIndex,
        int quantity = 1) =>
        _prototypes.StartPrototypeProduct(orderId, playerId, factoryEntityId, designSlotIndex, quantity);

    /// <summary>
    /// Removes one queued copy from the order of a saved design.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <returns>The remaining queue counter, which is zero when the order was cancelled.</returns>
    public int DecreasePrototypeQuantity(int playerId, Guid factoryEntityId, int designSlotIndex) =>
        _prototypes.DecreasePrototypeQuantity(playerId, factoryEntityId, designSlotIndex);

    /// <summary>
    /// Determines whether a queue counter can take the requested further copies.
    /// </summary>
    /// <param name="queuedCount">The copies the counter currently holds.</param>
    /// <param name="quantity">The requested copies, or the continuous production count.</param>
    /// <returns>Whether the request fits, which continuous production no longer does.</returns>
    public static bool CanQueue(int queuedCount, int quantity) =>
        ProductionQueue.CanQueue(queuedCount, quantity);

    /// <summary>
    /// Finds the running order of one unit product.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The queued unit product.</param>
    /// <returns>The order identifier, or <see langword="null"/> without a running order.</returns>
    public Guid? FindProductOrderId(int playerId, Guid producerEntityId, int productDefinitionId) =>
        _queue.FindProductOrderId(playerId, producerEntityId, productDefinitionId);

    /// <summary>
    /// Finds the running order of the design saved on one slot.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <returns>The order identifier, or <see langword="null"/> without a running order.</returns>
    public Guid? FindPrototypeOrderId(int playerId, Guid factoryEntityId, int designSlotIndex) =>
        _prototypes.FindPrototypeOrderId(playerId, factoryEntityId, designSlotIndex);

    /// <summary>
    /// Gets the queue counter one factory currently holds for a saved design.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <returns>The queued copy count, or zero without a design or matching order.</returns>
    public int GetPrototypeQuantity(int playerId, Guid factoryEntityId, int designSlotIndex) =>
        _prototypes.GetPrototypeQuantity(playerId, factoryEntityId, designSlotIndex);

    /// <summary>
    /// Determines whether one player can save a design on a factory slot.
    /// </summary>
    /// <param name="playerId">The player owning the factory.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The design to save.</param>
    /// <returns>
    /// <see langword="true"/> when the slot exists, the design fits its chassis, and the factory
    /// and the weapons research currently unlock every mounted module.
    /// </returns>
    public bool CanSavePrototypeDesign(
        int playerId,
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration) =>
        _prototypes.CanSavePrototypeDesign(playerId, factoryEntityId, designSlotIndex, configuration);

    /// <summary>Evaluates why one player can or cannot save a design on a factory slot.</summary>
    /// <param name="playerId">The player owning the factory.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The design to save.</param>
    /// <returns>The first rule preventing the save, or a successful status.</returns>
    public PrototypeDesignSaveStatus EvaluatePrototypeDesign(
        int playerId,
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration) =>
        _prototypes.EvaluatePrototypeDesign(playerId, factoryEntityId, designSlotIndex, configuration);

    /// <summary>
    /// Starts one regular or modular product against an explicit price and duration.
    /// </summary>
    /// <param name="orderId">The deterministic order identifier of a newly created order.</param>
    /// <param name="playerId">The ordering player.</param>
    /// <param name="producerEntityId">The concrete production building.</param>
    /// <param name="definition">The requested product.</param>
    /// <param name="totalCost">The charged price of one copy.</param>
    /// <param name="productionTimeSeconds">The charged production duration of one copy.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a prototype, or zero for a regular product.
    /// </param>
    /// <param name="quantity">The number of sequential unit copies.</param>
    /// <param name="placementPosition">The required position for a direct building.</param>
    /// <param name="constructionSiteId">The required site identifier for a direct building.</param>
    /// <returns>The new order, or the existing unit order whose queue counter grew.</returns>
    internal ProductionOrder StartProductOrder(
        Guid orderId,
        int playerId,
        Guid producerEntityId,
        ProductionDefinition definition,
        int totalCost,
        int productionTimeSeconds,
        int prototypeConfigurationWord,
        int quantity,
        FixedVector2? placementPosition,
        Guid? constructionSiteId)
    {
        PlayerProductionState player = GetPlayer(playerId);
        totalCost = player.GetProductionCost(totalCost);
        productionTimeSeconds = player.GetProductionTimeSeconds(productionTimeSeconds);
        ProductionAvailability availability = _availability.Evaluate(
            player,
            definition,
            producerEntityId);
        if (!availability.CanStart)
        {
            throw new InvalidOperationException(
                $"Product {definition.DefinitionId} cannot be started: {availability.BlockReason}.");
        }

        if (definition.RequiresPlacement)
        {
            if (quantity != 1 || placementPosition is not FixedVector2 position ||
                constructionSiteId is not Guid siteId || siteId == Guid.Empty)
            {
                throw new ArgumentException(
                    "A directly constructed building requires one quantity, a position, and a site identifier.");
            }

            ValidateNewOrderId(orderId);
            _buildingSystem.StartProductionConstruction(
                siteId,
                definition.DefinitionId,
                position,
                playerId);
        }
        else
        {
            if (placementPosition is not null || constructionSiteId is not null)
            {
                throw new ArgumentException("A unit order must not contain building placement data.");
            }

            ProductionOrder? queued = _queue.TryMerge(playerId, producerEntityId, definition.DefinitionId,
                prototypeConfigurationWord, quantity);
            if (queued is not null)
            {
                return queued;
            }

            ValidateNewOrderId(orderId);
        }

        var order = new ProductionOrder(
            orderId,
            playerId,
            producerEntityId,
            ProductionOrderKind.Product,
            definition.DefinitionId,
            constructionSiteId,
            totalCost,
            productionTimeSeconds,
            quantity,
            prototypeConfigurationWord);
        _orders.Add(order);
        return order;
    }

    /// <summary>
    /// Starts one building upgrade through a concrete research building.
    /// </summary>
    public ProductionOrder StartBuildingUpgrade(
        Guid orderId,
        int playerId,
        Guid researchBuildingId,
        Guid targetBuildingId) =>
        _upgrades.StartBuildingUpgrade(orderId, playerId, researchBuildingId, targetBuildingId);

    /// <summary>
    /// Pauses one active building upgrade without refunding or discarding its progress.
    /// </summary>
    /// <param name="orderId">The deterministic upgrade-order identifier.</param>
    /// <param name="playerId">The player that owns the upgrade.</param>
    public void PauseBuildingUpgrade(Guid orderId, int playerId) =>
        _upgrades.PauseBuildingUpgrade(orderId, playerId);

    /// <summary>
    /// Immediately raises all upgradeable buildings owned by one player to the match limit.
    /// </summary>
    /// <param name="playerId">The player receiving the debug upgrades.</param>
    /// <remarks>
    /// Existing upgrade orders are cancelled with their paid resources refunded. Weapons research
    /// is faction-wide and is therefore raised once through the player state.
    /// </remarks>
    internal void UpgradeAllBuildingsForDebug(int playerId)
    {
        PlayerProductionState player = GetPlayer(playerId);
        foreach (ProductionOrder order in _orders.Where(order =>
                     order.PlayerId == playerId &&
                     order.Kind == ProductionOrderKind.BuildingUpgrade).ToArray())
        {
            CancelOrder(order, refund: true);
        }

        Building[] buildings = _map.Entities.OfType<Building>()
            .Where(building => building.OwnerId == playerId)
            .ToArray();
        foreach (Building building in buildings.Where(building =>
                     UpgradeEffectResolver.IsUpgradeableBuilding(building.DefinitionId)))
        {
            while (building.UpgradeLevel < player.MaximumTechnologyLevel)
            {
                building.IncreaseUpgradeLevel(player.MaximumTechnologyLevel);
            }
        }
    }

    /// <summary>
    /// Removes one queued copy from a unit order and cancels the order at counter zero.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The queued unit product.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a queued prototype, or zero for a regular product.
    /// </param>
    /// <returns>The remaining queue counter, which is zero when the order was cancelled.</returns>
    public int DecreaseProductQuantity(
        int playerId,
        Guid producerEntityId,
        int productDefinitionId,
        int prototypeConfigurationWord = 0) =>
        _queue.DecreaseProductQuantity(playerId, producerEntityId, productDefinitionId, prototypeConfigurationWord);

    /// <summary>
    /// Gets the queue counter one producer currently holds for a unit product.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The queued unit product.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a queued prototype, or zero for a regular product.
    /// </param>
    /// <returns>The queued copy count, or zero without a matching order.</returns>
    public int GetProductQuantity(
        int playerId,
        Guid producerEntityId,
        int productDefinitionId,
        int prototypeConfigurationWord = 0) =>
        _queue.GetProductQuantity(playerId, producerEntityId, productDefinitionId, prototypeConfigurationWord);

    /// <summary>
    /// Cancels one order, refunds its currently paid copy, and removes a placed construction site.
    /// </summary>
    public void CancelOrder(Guid orderId, int playerId)
    {
        ProductionOrder order = _orders.FirstOrDefault(candidate => candidate.Id == orderId)
            ?? throw new KeyNotFoundException($"Production order {orderId} does not exist.");
        if (order.PlayerId != playerId)
        {
            throw new InvalidOperationException("A player cannot cancel another player's production order.");
        }

        CancelOrder(order, refund: true);
    }

    /// <summary>Advances production at 30 steps per second inside the 20-Hz simulation.</summary>
    public void AdvanceTick()
    {
        _productionStepAccumulator += OriginalProductionStepsPerSecond;
        while (_productionStepAccumulator >= GameRules.TicksPerSecond)
        {
            AdvanceProductionStep();
            _productionStepAccumulator -= GameRules.TicksPerSecond;
        }

        foreach (BuildingRecyclingRefund refund in
                 _buildingSystem.AdvanceTickWithRecyclingRefunds())
        {
            PlayerProductionState player = GetPlayer(refund.PlayerId);
            // Building recycling reports a base-price refund; discount it once, without a minimum credit.
            int amount = checked((int)((long)refund.Amount * player.ProductionCostPercent / 100));
            player.AddResources(amount, isIncome: false);
        }
        GameCoreLib.Economy.PassiveResourceSystem.AdvanceTick(_map, _players);
    }

    /// <summary>
    /// Restores the rational production scheduler remainder from a snapshot.
    /// </summary>
    internal void RestoreProductionStepAccumulator(int accumulator)
    {
        if ((uint)accumulator >= GameRules.TicksPerSecond)
        {
            throw new ArgumentOutOfRangeException(nameof(accumulator));
        }

        _productionStepAccumulator = accumulator;
    }

    /// <summary>
    /// Restores one already validated prototype design while loading a canonical snapshot.
    /// </summary>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The saved design.</param>
    internal void RestorePrototypeDesign(
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration) =>
        _prototypes.RestorePrototypeDesign(factoryEntityId, designSlotIndex, configuration);

    /// <summary>
    /// Adds one already validated order while restoring a canonical snapshot.
    /// </summary>
    internal void RestoreOrder(ProductionOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        ValidateNewOrderId(order.Id);
        if (!_players.ContainsKey(order.PlayerId))
        {
            throw new InvalidDataException("A restored production order references an unknown player.");
        }

        if (order.Kind == ProductionOrderKind.BuildingUpgrade)
        {
            ProductionOrder[] playerUpgrades = _orders.Where(candidate =>
                candidate.PlayerId == order.PlayerId &&
                candidate.Kind == ProductionOrderKind.BuildingUpgrade).ToArray();
            bool duplicateTarget = playerUpgrades.Any(candidate =>
                candidate.TargetEntityId == order.TargetEntityId);
            bool duplicateActive = !order.IsPaused && playerUpgrades.Any(candidate =>
                !candidate.IsPaused);
            bool duplicateFactionWide =
                UpgradeEffectResolver.IsFactionWideWeaponsBuilding(order.DefinitionId) &&
                playerUpgrades.Any(candidate =>
                    UpgradeEffectResolver.IsFactionWideWeaponsBuilding(candidate.DefinitionId));
            if (duplicateTarget || duplicateActive || duplicateFactionWide)
            {
                throw new InvalidDataException("The restored building upgrade conflicts with another order.");
            }
        }

        _orders.Add(order);
    }

    /// <summary>Processes one 30-Hz production scheduler step.</summary>
    private void AdvanceProductionStep()
    {
        RemoveOrdersWithUnavailableActors();
        _prototypes.RemoveDesignsOfLostFactories();
        var sharedCounts = new Dictionary<Guid, int>();
        foreach (ProductionOrder order in _orders)
        {
            if (order.Kind == ProductionOrderKind.Product)
            {
                sharedCounts.TryGetValue(order.ProducerEntityId, out int count);
                sharedCounts[order.ProducerEntityId] = checked(count + 1);
            }
        }

        foreach (ProductionOrder order in _orders.OrderBy(order => order.Id).ToArray())
        {
            if (order.IsPaused)
            {
                continue;
            }

            PlayerProductionState player = GetPlayer(order.PlayerId);
            if (player.Resources == 0 && order.RemainingCost > 0)
            {
                continue;
            }

            bool isPlacedBuildingProduct =
                order.Kind == ProductionOrderKind.Product &&
                ProductionDefinitionCatalog.Get(order.DefinitionId).RequiresPlacement;
            int tickRate = ProductionTiming.EffectiveRate(order.BaseTickRate,
                order.Kind == ProductionOrderKind.Product ? sharedCounts[order.ProducerEntityId] : 1,
                isPlacedBuildingProduct || order.Kind == ProductionOrderKind.BuildingUpgrade,
                BuildingSpeedMultiplier);

            bool completed = order.AdvancePayment(tickRate, player);
            UpdateConstructionSiteProgress(order);
            if (completed)
            {
                if (_completion.CompleteCurrentCopy(order, player))
                {
                    _orders.Remove(order);
                }
            }
        }
    }

    /// <summary>
    /// Cancels orders whose producer or upgrade target no longer exists operationally.
    /// </summary>
    private void RemoveOrdersWithUnavailableActors()
    {
        foreach (ProductionOrder order in _orders.ToArray())
        {
            // A reconstructed headquarters pays for its own site instead of using a lost producer.
            bool isHeadquartersReconstruction = order.Kind == ProductionOrderKind.Product &&
                order.DefinitionId is >= 72 and <= 74 && order.ProducerEntityId == order.TargetEntityId;
            bool producerAvailable = isHeadquartersReconstruction ||
                _map.TryGetEntity(order.ProducerEntityId, out GameEntity? producerEntity) &&
                producerEntity is Building producer &&
                producer.OwnerId == order.PlayerId &&
                producer.State == StructureState.Operational;
            bool targetAvailable = order.Kind != ProductionOrderKind.BuildingUpgrade ||
                order.TargetEntityId is Guid targetId &&
                _map.TryGetEntity(targetId, out GameEntity? targetEntity) &&
                targetEntity is Building target &&
                target.OwnerId == order.PlayerId &&
                target.State == StructureState.Operational;
            bool constructionSiteAvailable =
                order.Kind != ProductionOrderKind.Product ||
                order.TargetEntityId is not Guid constructionSiteId ||
                _map.TryGetEntity(constructionSiteId, out GameEntity? siteEntity) &&
                siteEntity is StructureEntity structure &&
                structure.OwnerId == order.PlayerId &&
                structure.State == StructureState.Constructing &&
                structure.IsProductionManaged;
            if (!producerAvailable || !targetAvailable || !constructionSiteAvailable)
            {
                CancelOrder(order, refund: true);
            }
        }
    }

    /// <summary>
    /// Updates the visual construction progress of a building product order.
    /// </summary>
    private void UpdateConstructionSiteProgress(ProductionOrder order)
    {
        if (order.Kind != ProductionOrderKind.Product || order.TargetEntityId is not Guid targetId)
        {
            return;
        }

        _buildingSystem.SetProductionConstructionProgress(targetId, order.Progress);
    }

    /// <summary>
    /// Deploys one completed mobile product through the normal producer spawn path.
    /// </summary>
    /// <param name="entityId">The deterministic identifier assigned to the new unit.</param>
    /// <param name="playerId">The owner of the producer and completed unit.</param>
    /// <param name="producerEntityId">The operational building used as spawn source.</param>
    /// <param name="productDefinitionId">The completed product definition.</param>
    /// <param name="prototypeConfigurationWord">The optional prototype module configuration.</param>
    /// <returns><see langword="false"/> when no free spawn cell exists.</returns>
    internal bool TryDeployCompletedUnit(
        Guid entityId,
        int playerId,
        Guid producerEntityId,
        int productDefinitionId,
        int prototypeConfigurationWord = 0) =>
        _completion.TryDeployCompletedUnit(entityId, playerId, producerEntityId, productDefinitionId, prototypeConfigurationWord);

    /// <summary>
    /// Cancels an order internally and optionally refunds the current paid amount.
    /// </summary>
    internal void CancelOrder(ProductionOrder order, bool refund)
    {
        if (refund)
        {
            GetPlayer(order.PlayerId).AddResources(order.PaidCost, isIncome: false);
        }

        if (order.Kind == ProductionOrderKind.Product &&
            order.TargetEntityId is Guid targetId &&
            _map.TryGetEntity(targetId, out GameEntity? targetEntity) &&
            targetEntity is StructureEntity
            {
                State: StructureState.Constructing,
                IsProductionManaged: true,
            } constructionSite)
        {
            _buildingSystem.CancelProductionConstruction(constructionSite.Id);
        }

        _orders.Remove(order);
    }

    /// <summary>
    /// Returns one player state or throws for an unknown player identifier.
    /// </summary>
    internal PlayerProductionState GetPlayer(int playerId) =>
        _players.TryGetValue(playerId, out PlayerProductionState? player)
            ? player
            : throw new KeyNotFoundException($"Player {playerId} has no production state.");

    /// <summary>
    /// Finds one owned operational building by runtime identifier.
    /// </summary>
    internal Building FindOperationalOwnedBuilding(Guid buildingId, int playerId) =>
        _map.TryGetEntity(buildingId, out GameEntity? entity) &&
        entity is Building building &&
        building.OwnerId == playerId &&
        building.State == StructureState.Operational
            ? building
            : throw new InvalidOperationException(
                $"Building {buildingId} is not an operational building owned by player {playerId}.");

    /// <summary>
    /// Validates that a new order uses a non-empty unique identifier.
    /// </summary>
    internal void ValidateNewOrderId(Guid orderId)
    {
        if (orderId == Guid.Empty || _orders.Any(order => order.Id == orderId))
        {
            throw new InvalidOperationException("A production order identifier must be non-empty and unique.");
        }
    }

    /// <summary>
    /// Derives a stable entity identifier from an order and its zero-based completed-copy count.
    /// </summary>
    /// <param name="orderId">The deterministic production-order identifier.</param>
    /// <param name="playerId">The owner whose namespace prevents cross-player collisions.</param>
    /// <param name="completedCount">The number of copies completed before this product.</param>
    /// <returns>The deterministic product identifier.</returns>
    public static Guid CreateProducedEntityId(Guid orderId, int playerId, int completedCount)
    {
        // The player takes the upper half of the sequence, the copy number the lower one.
        ulong sequence = (ulong)(uint)playerId << 32 | (uint)completedCount;
        return DeterministicEntityId.Derive(orderId, sequence, DeterministicEntityId.ProducedUnitSalt);
    }
}
