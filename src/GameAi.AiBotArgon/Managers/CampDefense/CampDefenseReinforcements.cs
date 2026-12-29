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

using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Requests defender batches, balances army production and claims the units from accepted or resumed orders.</summary>
internal sealed class CampDefenseReinforcements
{
    private const int ReserveSectorId = CampThreatTracker.InnerAreaId;
    private const int MaximumSafetyDefenders = 48;
    private const int MaximumBatch = 3;

    /// <summary>The resources free in the surplus class from which the camp builds towers on free sites.</summary>
    private const int SurplusResources = 2000;

    /// <summary>How long the camp waits at most for the army's turn without a threat: one minute.</summary>
    private const int ArmyTurnTicks = 60 * GameRules.TicksPerSecond;
    private readonly SurplusTowers _towers = new();
    private readonly HashSet<Guid> _knownUnitIds = [];
    private readonly Dictionary<int, int> _expectedProducedUnits = [];
    private readonly Dictionary<int, int> _lastProductionProgressTicks = [];
    private Dictionary<int, ProductionRequest> _pendingProductions = [];

    /// <summary>Whether a defender batch without a threat was accepted since the last decision.</summary>
    private bool _calmBatchAccepted;
    private int _nextResponseTick;

    /// <summary>Gets the cost of the one immediate counter awaiting dispatch.</summary>
    internal int ResponseCost { get; private set; }

    /// <summary>The army's accepted batches and the tick when the camp's last batch without a threat was accepted.</summary>
    private (int ArmyBatches, int Tick)? _lastCalmBatch;
    private readonly CampDefensePosts _posts;
    private readonly CampDefenseThreats _threats;
    private readonly DefenderAssignments _assignments;
    private readonly DefenderRecovery _recovery;

    /// <summary>Creates reinforcement production and delivery tracking for the camp.</summary>
    internal CampDefenseReinforcements(CampDefensePosts posts, CampDefenseThreats threats,
        DefenderAssignments assignments, DefenderRecovery recovery)
    {
        _posts = posts;
        _threats = threats;
        _assignments = assignments;
        _recovery = recovery;
    }

    /// <summary>Gets whether requested or accepted defender batches still have to arrive.</summary>
    internal bool HasProductionUnderWay => _pendingProductions.Count > 0 || _expectedProducedUnits.Count > 0;

    /// <summary>Gets whether the last production assessment found urgent defender demand.</summary>
    internal bool IsThreatened { get; private set; }

    /// <summary>Gets production requests waiting for their command result.</summary>
    internal IReadOnlyCollection<ProductionRequest> PendingProductions => _pendingProductions.Values;

    /// <summary>Marks starting or returned units as known so they cannot consume an expected delivery.</summary>
    internal void ObserveUnits(IEnumerable<Guid> unitIds) => _knownUnitIds.UnionWith(unitIds);

    /// <summary>Expects the ground combat units still being produced when a match is resumed.</summary>
    internal void ExpectRunningOrders(AiWorldView world)
    {
        foreach (AiProductionOrderObservation order in world.OwnOrders)
        {
            ProductionDefinition product = ProductionDefinitionCatalog.Get(order.DefinitionId);
            if (order.Kind != ProductionOrderKind.Product ||
                product.Kind is not (ProductionProductKind.Infantry or ProductionProductKind.Vehicle) ||
                !CombatLoadoutResolver.TryResolve(order.DefinitionId, 0, out CombatDefinition? combat) ||
                !combat.IsArmed || !combat.HasUsableRange)
            {
                continue;
            }

            _expectedProducedUnits[order.DefinitionId] =
                _expectedProducedUnits.GetValueOrDefault(order.DefinitionId) + order.RemainingCount;
            _lastProductionProgressTicks[order.DefinitionId] = world.CurrentTick;
        }
    }

    /// <summary>Claims units produced by defense requests without taking unrelated new units.</summary>
    /// <remarks>
    /// While an opening order still claims its units, new units stay unknown, so a defender that
    /// appears in that moment is claimed once the opening order is complete.
    /// </remarks>
    internal void ClaimProducedUnits(DecisionContext context, UnitOrderBook unitOrders, GameManager owner)
    {
        foreach (AiMobileObservation unit in context.World.OwnUnitObservations)
        {
            if (unitOrders.HasIncompleteOrders)
            {
                break;
            }

            if (!_knownUnitIds.Add(unit.Id) || unitOrders.AssignedUnitIds.Contains(unit.Id) ||
                _expectedProducedUnits.GetValueOrDefault(unit.DefinitionId) == 0 ||
                context.IsOwnedByAnother(owner, unit.Id))
            {
                continue;
            }

            unitOrders.AssignExistingUnits([unit.Id]);
            _expectedProducedUnits[unit.DefinitionId]--;
            _lastProductionProgressTicks[unit.DefinitionId] = context.CurrentTick;
        }

        foreach (int definitionId in _expectedProducedUnits.Keys.ToArray())
        {
            if (_expectedProducedUnits[definitionId] == 0)
            {
                _expectedProducedUnits.Remove(definitionId);
                _lastProductionProgressTicks.Remove(definitionId);
                continue;
            }

            if (context.World.OwnOrders.Any(order => order.DefinitionId == definitionId &&
                    order.Kind == ProductionOrderKind.Product))
            {
                _lastProductionProgressTicks[definitionId] = context.CurrentTick;
            }
            else if (context.CurrentTick - _lastProductionProgressTicks[definitionId] >
                     10 * GameRules.TicksPerSecond)
            {
                _expectedProducedUnits.Remove(definitionId);
                _lastProductionProgressTicks.Remove(definitionId);
            }
        }
    }

    /// <summary>Requests replacement defenders, at most one batch per kind of producer.</summary>
    /// <remarks>
    /// Production is urgent (<see cref="BudgetClass.Emergency"/>) while a threatened area needs more defenders than
    /// its minimum, and during the opening while the strongest enemy army seen outnumbers the camp; otherwise it
    /// belongs to <see cref="BudgetClass.Army"/>. Either way it orders only what the resources free in its class pay:
    /// the game pays running orders oldest first, so copies queued beyond the money took the income from a power
    /// station ordered later, which then waited for minutes under a siege. Until the opening hands the camp over
    /// (<see cref="OpeningManager.IsHandedOver"/>) it answers a threat and the strongest enemy army seen, one batch at
    /// a time. After that and without a threat, the camp first holds what the strongest enemy army seen needs; beyond
    /// that, the camp and the army's production take turns, one batch each. From <see cref="SurplusResources"/> free
    /// in <see cref="BudgetClass.Surplus"/> on, what is left over fills the free tower sites.
    /// </remarks>
    internal void Request(DecisionContext context, OpeningManager opening,
        IReadOnlyList<AiMobileObservation> defenders, UnitOrderBook unitOrders, IProductionOrderClient client)
    {
        ResponseCost = 0;
        if (unitOrders.HasIncompleteOrders)
        {
            return;
        }

        int threatenedDemand = _posts.Sectors.Values.Sum(sector => _threats.Demand(sector.Id) - CampDefenseThreats.MinimumOf(sector));
        IsThreatened = threatenedDemand > 0;
        int fitDefenders = defenders.Count(_recovery.IsFitForFrontline);
        bool isOutnumbered = !opening.IsHandedOver &&
            fitDefenders + _expectedProducedUnits.Values.Sum() < SeenArmyDefenders(context.WorldModel);
        BudgetClass budgetClass = IsThreatened || isOutnumbered ? BudgetClass.Emergency : BudgetClass.Army;

        // Without a threat the income, rebuilding and technology come first: their requests keep their price.
        ProductionManager production = context.Manager<ProductionManager>();
        int freeResources = production.FreeResources(context.World, budgetClass);

        // Money that even the army's production leaves over becomes towers on the free sites.
        bool isCalm = opening.IsHandedOver && !IsThreatened;
        bool hasSurplus = isCalm && production.FreeResources(context.World, BudgetClass.Surplus) >= SurplusResources;
        _towers.Update(context, _posts.Camp, hasSurplus);

        CombatManager combat = context.Manager<CombatManager>();
        int desired = DesiredDefenders(context.WorldModel, opening, threatenedDemand,
            combat.WantsArmyProduction && !combat.IsArmyFull);
        int shortage = desired - fitDefenders - _expectedProducedUnits.Values.Sum();

        // Without a threat, once the camp holds what the strongest enemy army seen needs, the camp and the army take
        // turns, one batch each; the camp waits at most a minute for the army's turn. Only one of them has a batch
        // under way, because the game adds equal products to one order and the camp would claim the army's units. A
        // full army orders nothing, so the camp does not wait for it.
        if (_calmBatchAccepted)
        {
            _lastCalmBatch = (combat.ArmyBatches, context.CurrentTick);
            _calmBatchAccepted = false;
        }

        bool isArmyTurn = _lastCalmBatch is { } lastCalmBatch && lastCalmBatch.ArmyBatches == combat.ArmyBatches &&
            context.CurrentTick - lastCalmBatch.Tick < ArmyTurnTicks;
        bool coversSeenArmy = defenders.Count(_recovery.IsFitForFrontline) >= SeenArmyDefenders(context.WorldModel);
        bool yieldsToArmy = !IsThreatened && combat.WantsArmyProduction &&
            (combat.IsArmyProductionUnderWay || isArmyTurn && coversSeenArmy && !combat.IsArmyFull);

        // An accepted batch shows up among the orders only a few ticks later, so the opening waits
        // for its units before it measures the free resources again.
        bool mayRequest = shortage > 0 && !yieldsToArmy && (opening.IsHandedOver || _expectedProducedUnits.Count == 0);
        IReadOnlyList<UnitCandidate> products = mayRequest
            ? CampDefenseProductionPlanner.Select(context, _threats.Active, defenders, _threats.StrongEnemies.EnemyIds)
            : [];

        if (!opening.IsHandedOver && opening.Site is { } site && IsThreatened &&
            context.CurrentTick >= _nextResponseTick && _expectedProducedUnits.Count == 0 &&
            OpeningResponse.Choose(context.World, site.HeadquartersAnchor, defenders, _threats.Active,
                freeResources) is { } counter)
        {
            int price = ProductionBudget.Price(context.World, counter);
            if (shortage <= 0 || products.Count == 0 ||
                freeResources < price + ProductionBudget.UpgradePrice(context.World))
            {
                products = [counter];
                shortage = 1;
                ResponseCost = price;
            }
        }

        // A kind of producer gets its next batch only once the units of the last one have appeared: the game adds the
        // batch to the running order, and a long queue ties up money that the factory cannot spend any faster.
        var requests = new Dictionary<int, ProductionRequest>();
        foreach (UnitCandidate product in products)
        {
            int price = ProductionBudget.Price(context.World, product);
            int quantity = Math.Min(Math.Min(MaximumBatch, shortage), freeResources / Math.Max(1, price));
            bool isBatchUnderWay = _expectedProducedUnits.Keys.Any(definitionId =>
                ProductionDefinitionCatalog.Get(definitionId).ProducerDefinitionId == product.ProducerDefinitionId);
            if (quantity <= 0 || isBatchUnderWay)
            {
                continue;
            }

            ProductionRequest request = _pendingProductions.TryGetValue(product.ProducerDefinitionId,
                    out ProductionRequest? pending) &&
                pending.DefinitionId == product.DefinitionId && pending.Design == product.Design &&
                pending.Class == budgetClass && pending.Quantity <= quantity
                    ? pending
                    : new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Produce,
                        product.DefinitionId, quantity, budgetClass, Design: product.Design);
            if (!ReferenceEquals(request, pending))
            {
                context.World.Decisions.Record(nameof(CampDefenseManager), "RequestDefenders", threatenedDemand > 0
                        ? "threatened areas demand more defenders"
                        : "the camp keeps its minimum defenders or matches the strongest army seen",
                    request.Id, values: new Dictionary<string, object?>
                    {
                        ["definitionId"] = product.DefinitionId,
                        ["quantity"] = request.Quantity,
                        ["class"] = budgetClass.ToString(),
                        ["desiredDefenders"] = desired,
                        ["shortage"] = shortage,
                        ["threatenedDemand"] = threatenedDemand,
                        ["freeResources"] = freeResources,
                        ["surplus"] = hasSurplus,
                        ["openingHandedOver"] = opening.IsHandedOver,
                    });
            }

            requests.Add(product.ProducerDefinitionId, request);
            shortage -= request.Quantity;
            freeResources -= request.Quantity * price;
            if (!opening.IsHandedOver || shortage <= 0)
            {
                break;
            }
        }

        foreach (ProductionRequest pending in _pendingProductions.Values.Where(pending =>
            !requests.ContainsValue(pending)))
        {
            production.Cancel(pending.Id);
        }

        _pendingProductions = requests;
        foreach (ProductionRequest request in requests.Values)
        {
            _lastProductionProgressTicks.TryAdd(request.DefinitionId, context.CurrentTick);
            production.Submit(request, client);
        }
    }

    /// <summary>Gets how many fit defenders the camp should have.</summary>
    /// <remarks>
    /// Once the opening has handed the camp over, the camp keeps every area's minimum plus what its threats demand, or
    /// as many defenders as the strongest enemy army seen so far needs, whichever is more. When no army forms, because
    /// no enemy place can be reached on the ground, or the army is full, the camp takes the money instead and fills its
    /// posts up to the safety maximum. Before, the camp answers a threat and holds what the strongest enemy army seen
    /// needs (A5, the safe opening): Helium as Ashborn put its whole start money into a dozen Berzerkers by 3.5 min,
    /// while Argon kept 1400 to 1700 resources reserved for its next economy goal and held three defenders, and 13 of
    /// 90 camps against Helium Extreme fell before 25 min.
    /// </remarks>
    /// <param name="worldModel">The world model with the enemy unit types seen.</param>
    /// <param name="opening">The opening, which decides whether only threats are answered.</param>
    /// <param name="threatenedDemand">The defenders the threatened areas need beyond their minimum.</param>
    /// <param name="hasArmy">Whether the combat manager forms an army that still has room.</param>
    /// <returns>The number of fit defenders, limited by the posts and the safety maximum.</returns>
    private int DesiredDefenders(WorldModel worldModel, OpeningManager opening, int threatenedDemand, bool hasArmy)
    {
        int target;
        if (opening.IsHandedOver && !hasArmy)
        {
            target = MaximumSafetyDefenders;
        }
        else if (opening.IsHandedOver)
        {
            int baseline = _posts.Sectors.Values.Where(sector => sector.Id != ReserveSectorId)
                .Sum(sector => sector.Minimum) + CampDefenseThreats.MinimumReserve;
            target = Math.Max(baseline + threatenedDemand, SeenArmyDefenders(worldModel));
        }
        else
        {
            target = Math.Max(threatenedDemand > 0 ? OpeningDemand() : 0, SeenArmyDefenders(worldModel));
        }

        return Math.Min(Math.Min(_posts.UsableCapacity(_assignments.Positions), MaximumSafetyDefenders), target);
    }

    /// <summary>Converts the strongest enemy army seen so far into a number of average defenders.</summary>
    /// <remarks>
    /// Every armed enemy type counts with the most units of it seen at once and full hit points. The result is limited
    /// to <see cref="MaximumSafetyDefenders"/>, which the camp never exceeds; without the limit, a camp facing a large
    /// army never held enough to give the army its turn. Counting only the units known within the last three minutes
    /// instead let the army produce while Helium prepared its next attack, and the camp lacked those defenders then.
    /// </remarks>
    private int SeenArmyDefenders(WorldModel worldModel)
    {
        long power = 0;
        foreach (EnemyUnitSighting type in worldModel.EnemyUnitTypes)
        {
            if (CombatDefinitionCatalog.TryGet(type.DefinitionId, out CombatDefinition? combat) &&
                UnitDefinitionCatalog.TryGet(type.DefinitionId, out UnitDefinition? unit))
            {
                power += (long)type.MaximumCountSeen *
                    CombatPower.Of(combat, unit.MaximumHitPoints, againstAir: false);
            }
        }

        return (int)Math.Min(MaximumSafetyDefenders, (power + _threats.ReferenceGroundPower / 2) / _threats.ReferenceGroundPower);
    }

    /// <summary>Gets how many defenders the camp needs to answer its threats while the opening runs.</summary>
    /// <remarks>
    /// Threatened areas need their full demand. Every other approach keeps one of its defenders,
    /// because <see cref="DefenderAssignments"/> lets it give away all others to a threatened area.
    /// </remarks>
    private int OpeningDemand()
    {
        Dictionary<int, int> counts = _assignments.CountAssigned();
        int demand = 0;
        foreach (DefenseSector sector in _posts.Sectors.Values)
        {
            if (_threats.Active.ContainsKey(sector.Id))
            {
                demand += _threats.Demand(sector.Id);
            }
            else if (sector.Id != ReserveSectorId)
            {
                demand += Math.Min(1, counts[sector.Id]);
            }
        }

        return demand;
    }

    /// <summary>Tracks accepted batches until their produced defenders have arrived.</summary>
    internal void OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (!result.Accepted)
        {
            return;
        }

        foreach ((int producerDefinitionId, ProductionRequest request) in _pendingProductions.ToArray())
        {
            if (request.Id == requestId)
            {
                _expectedProducedUnits[request.DefinitionId] =
                    _expectedProducedUnits.GetValueOrDefault(request.DefinitionId) + request.Quantity;
                if (ResponseCost > 0)
                {
                    _nextResponseTick = _lastProductionProgressTicks[request.DefinitionId] +
                        OpeningResponse.ResponseSeconds * GameRules.TicksPerSecond;
                }

                _pendingProductions.Remove(producerDefinitionId);
                _calmBatchAccepted |= request.Class == BudgetClass.Army;
            }
        }
    }
}
