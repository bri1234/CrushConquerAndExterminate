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

using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Units;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Orders the army's units and claims them when they leave the factory.</summary>
/// <remarks>
/// Every kind of producer works on as many batches of up to <see cref="MaximumBatch"/> units at a time as it has
/// eligible factories, chosen by <see cref="UnitChoice"/> against the enemy types seen in the match and the towers at
/// the army's goal; the production manager gives each batch to the factory with the fewest running orders. A batch is
/// paid only from the resources free in <see cref="BudgetClass.Army"/>. The game adds a product to a running order of
/// the same kind at the factory, so the units are not tied to an order: a new unit of an ordered definition that no
/// other manager claimed belongs to the army. A batch whose definition has no running order for
/// <see cref="ProgressTimeoutTicks"/> is given up.
/// </remarks>
internal sealed class ArmyProduction : IProductionOrderClient
{
    /// <summary>The most units ordered at once from one kind of producer.</summary>
    internal const int MaximumBatch = 3;

    /// <summary>How long an expected unit may show no running order before it is given up: ten seconds.</summary>
    private const int ProgressTimeoutTicks = 10 * GameRules.TicksPerSecond;

    private readonly HashSet<Guid> _knownUnitIds = [];

    /// <summary>The accepted batches whose units have not all left the factory, oldest first.</summary>
    private readonly List<ArmyBatch> _batches = [];
    private readonly Dictionary<int, int> _progressTicks = [];

    /// <summary>The requests not yet carried out, by producer definition.</summary>
    private Dictionary<int, ProductionRequest> _pendingRequests = [];

    /// <summary>Gets the number of ordered units that have not left the factory yet.</summary>
    internal int ExpectedUnits => _batches.Sum(batch => batch.Remaining);

    /// <summary>Gets the number of batches the game accepted so far.</summary>
    internal int AcceptedBatches { get; private set; }

    /// <summary>Gets whether a request waits for its command or ordered units have not left the factory yet.</summary>
    internal bool IsUnderWay => _pendingRequests.Count > 0 || _batches.Count > 0;

    /// <summary>Marks the units present at the start, so that they are never taken for produced ones.</summary>
    /// <param name="world">The world view of the preparation.</param>
    internal void Prepare(AiWorldView world) =>
        _knownUnitIds.UnionWith(world.OwnUnitObservations.Select(unit => unit.Id));

    /// <summary>Claims the new units of ordered definitions that no other manager owns.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="owner">The combat manager, which owns the claimed units.</param>
    /// <returns>The claimed units, ordered by identifier.</returns>
    internal Guid[] ClaimProduced(DecisionContext context, GameManager owner)
    {
        var claimed = new List<Guid>();
        foreach (AiMobileObservation unit in context.World.OwnUnitObservations.OrderBy(unit => unit.Id))
        {
            ArmyBatch? batch = _batches.FirstOrDefault(batch => batch.DefinitionId == unit.DefinitionId);
            if (!_knownUnitIds.Add(unit.Id) || batch is null || context.IsOwnedByAnother(owner, unit.Id))
            {
                continue;
            }

            claimed.Add(unit.Id);
            batch.Remaining--;
            _progressTicks[unit.DefinitionId] = context.CurrentTick;
            if (batch.Remaining == 0)
            {
                _batches.Remove(batch);
            }

            if (_batches.All(other => other.DefinitionId != unit.DefinitionId))
            {
                _progressTicks.Remove(unit.DefinitionId);
            }
        }

        foreach (int definitionId in _batches.Select(batch => batch.DefinitionId).Distinct().Order().ToArray())
        {
            if (context.World.OwnOrders.Any(order => order.DefinitionId == definitionId &&
                    order.Kind == ProductionOrderKind.Product))
            {
                _progressTicks[definitionId] = context.CurrentTick;
            }
            else if (context.CurrentTick - _progressTicks.GetValueOrDefault(definitionId, context.CurrentTick) >
                     ProgressTimeoutTicks)
            {
                _batches.RemoveAll(batch => batch.DefinitionId == definitionId);
                _progressTicks.Remove(definitionId);
            }
        }

        return [.. claimed];
    }

    /// <summary>Requests the next batch for every kind of producer that has an eligible factory without one.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="enemies">The enemies the army prepares for.</param>
    /// <param name="army">The army's units, used to judge its share of air defense.</param>
    /// <param name="freeResources">The resources the army may spend.</param>
    /// <param name="room">The most units the army may order in this decision; zero orders nothing.</param>
    /// <param name="amphibiousOnly">Whether the goal lies across water, so that only amphibious units are useful.</param>
    internal void Update(DecisionContext context, IReadOnlyList<EnemyKind> enemies,
        IReadOnlyList<AiMobileObservation> army, int freeResources, int room, bool amphibiousOnly = false)
    {
        var requests = new Dictionary<int, ProductionRequest>();
        IReadOnlyList<UnitCandidate> products = room > 0
            ? UnitChoice.Rank(context.World, enemies, needsGround: true, army, amphibiousOnly, slots: room)
            : [];
        foreach (UnitCandidate product in products)
        {
            int batches = _batches.Count(batch =>
                ProductionDefinitionCatalog.Get(batch.DefinitionId).ProducerDefinitionId == product.ProducerDefinitionId);
            int price = ProductionBudget.Price(context.World, product);
            if (product.Design is null && requests.Count == 0 && batches == 0 && price > freeResources)
            {
                freeResources = context.Manager<ProductionManager>()
                    .IdleFactoryFunds(context.World, product.DefinitionId, freeResources);
            }

            int quantity = Math.Min(Math.Min(MaximumBatch, room), freeResources / Math.Max(1, price));
            if (batches >= context.World.FindProducers(product.DefinitionId).Count || quantity <= 0)
            {
                continue;
            }

            ProductionRequest request = _pendingRequests.TryGetValue(product.ProducerDefinitionId,
                    out ProductionRequest? pending) &&
                pending.DefinitionId == product.DefinitionId && pending.Design == product.Design &&
                pending.Quantity <= quantity
                    ? pending
                    : new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Produce, product.DefinitionId,
                        quantity, BudgetClass.Army, Design: product.Design);
            if (!ReferenceEquals(request, pending))
            {
                context.World.Decisions.Record(nameof(CombatManager), "RequestArmy",
                    "free resources pay a batch for the army", request.Id,
                    values: new Dictionary<string, object?>
                    {
                        ["definitionId"] = request.DefinitionId,
                        ["quantity"] = request.Quantity,
                        ["armyUnits"] = army.Count,
                        ["batchesUnderWay"] = batches,
                        ["freeResources"] = freeResources,
                    });
            }

            requests.Add(product.ProducerDefinitionId, request);
            freeResources -= request.Quantity * price;
            room -= request.Quantity;
        }

        ProductionManager production = context.Manager<ProductionManager>();
        foreach (ProductionRequest pending in _pendingRequests.Values.Where(pending => !requests.ContainsValue(pending)))
        {
            production.Cancel(pending.Id);
        }

        _pendingRequests = requests;
        foreach (ProductionRequest request in requests.Values)
        {
            // The order shows up in the decision after the command, so its progress counts from the last request.
            _progressTicks[request.DefinitionId] = context.CurrentTick;
            production.Submit(request, this);
        }
    }

    /// <inheritdoc/>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (!result.Accepted)
        {
            return;
        }

        foreach ((int producerDefinitionId, ProductionRequest request) in _pendingRequests.ToArray())
        {
            if (request.Id == requestId)
            {
                _batches.Add(new ArmyBatch(request.DefinitionId, request.Quantity));
                _pendingRequests.Remove(producerDefinitionId);
                AcceptedBatches++;
            }
        }
    }

    /// <summary>One accepted batch and the units of it that have not left the factory yet.</summary>
    /// <param name="definitionId">The ordered unit definition.</param>
    /// <param name="remaining">The ordered quantity.</param>
    private sealed class ArmyBatch(int definitionId, int remaining)
    {
        /// <summary>Gets the ordered unit definition.</summary>
        internal int DefinitionId { get; } = definitionId;

        /// <summary>Gets or sets the units of the batch that have not left the factory yet.</summary>
        internal int Remaining { get; set; } = remaining;
    }
}
