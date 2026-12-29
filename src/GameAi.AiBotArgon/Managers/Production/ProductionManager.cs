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

using GameAi.AiBotArgon.Managers.Base;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotArgon.Managers.Production;

/// <summary>
/// Executes production requests submitted by the other managers, highest spending class first.
/// </summary>
/// <remarks>
/// Within a class the older request comes first. One decision carries out requests until half of its command
/// budget is used, so that the other half stays for unit commands, but at most one building upgrade, because the
/// game runs a single upgrade at a time. A request whose producer, site or research building is not ready is skipped
/// and tried again in the next decision. Units go to the eligible producer with the fewest running orders, so that a
/// second factory takes the next batch while the first one is busy. A command accepted in this decision shows up as
/// an order only in the next observation, so until then its price counts against every class.
/// </remarks>
public sealed class ProductionManager : GameManager
{
    private readonly Dictionary<Guid, (ProductionRequest Request, IProductionOrderClient Client, long Sequence)> _pending = [];
    private readonly Dictionary<Guid, AiCommandStatus> _recordedRejections = [];
    private readonly Dictionary<IProductionOrderClient, (BudgetClass Class, int Amount)> _reservations = [];

    /// <summary>The prices of the requests accepted in the decision of <see cref="_acceptedTick"/>.</summary>
    private readonly List<int> _acceptedPrices = [];
    private int _acceptedTick = -1;
    private long _nextSequence;

    /// <summary>Stores a request until its game command is accepted or it is cancelled.</summary>
    /// <param name="request">The requested production action.</param>
    /// <param name="client">The manager receiving command results.</param>
    internal void Submit(ProductionRequest request, IProductionOrderClient client)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(client);
        if (_pending.ContainsKey(request.Id))
        {
            return;
        }

        _pending.Add(request.Id, (request, client, _nextSequence++));
    }

    /// <summary>Gets whether another manager's request to build a definition waits for its command.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="client">The manager asking, whose own requests do not count.</param>
    /// <returns>Whether such a request is pending.</returns>
    internal bool IsBuildRequested(int definitionId, IProductionOrderClient client) =>
        _pending.Values.Any(pending => pending.Client != client &&
            pending.Request is { Kind: ProductionRequestKind.Build } request && request.DefinitionId == definitionId);

    /// <summary>Removes a request whose goal can no longer proceed.</summary>
    /// <param name="requestId">The request to remove.</param>
    internal void Cancel(Guid requestId)
    {
        _pending.Remove(requestId);
        _recordedRejections.Remove(requestId);
    }

    /// <summary>Keeps an amount from every lower class until the owner changes or clears it.</summary>
    /// <remarks>
    /// A request reserves its price by itself; this is for money a manager will need before it can request it, such
    /// as the power station of an oil route whose mobile extractor is still on its way.
    /// </remarks>
    /// <param name="owner">The manager holding the reservation.</param>
    /// <param name="budgetClass">The class of the reservation.</param>
    /// <param name="amount">The amount; zero clears the reservation.</param>
    internal void Reserve(IProductionOrderClient owner, BudgetClass budgetClass, int amount)
    {
        if (amount > 0)
        {
            _reservations[owner] = (budgetClass, amount);
        }
        else
        {
            _reservations.Remove(owner);
        }
    }

    /// <summary>Gets the resources free for one class (<see cref="ProductionBudget"/>).</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="budgetClass">The class asking.</param>
    /// <returns>
    /// The uncommitted resources minus the claims of every higher class and the requests accepted in this decision.
    /// </returns>
    internal int FreeResources(AiWorldView world, BudgetClass budgetClass) =>
        ProductionBudget.Free(world, budgetClass, _pending.Values
            .Select(pending => (pending.Request.Class, ProductionBudget.Price(world, pending.Request)))
            .Concat(_reservations.Values)) -
        (_acceptedTick == world.CurrentTick ? _acceptedPrices.Sum() : 0);

    /// <summary>Lets an idle factory draw on optional research that cannot start this turn.</summary>
    internal int IdleFactoryFunds(AiWorldView world, int product, int available)
    {
        if (ProductionBudget.Price(world, product) <= available ||
            !world.FindProducers(product).Any(factory => world.CanStart(product, factory.Id) &&
                !world.OwnOrders.Any(order => order.ProducerEntityId == factory.Id)))
        {
            return available;
        }

        // The ordinary budget already protects accepted orders, running queues and all supply claims.
        // Restore only the price of an optional, unavailable upgrade, and only for one affordable unit.
        foreach (var (request, _, _) in _pending.Values)
        {
            if (request is not { Class: BudgetClass.Technology, Kind: ProductionRequestKind.Upgrade }) continue;

            int price = ProductionBudget.Price(world, product);
            if (available + ProductionBudget.Price(world, request) >= price && FindUpgrade(world, request) is null)
                return price;
        }

        return available;
    }

    /// <inheritdoc/>
    protected override void OnDecide(DecisionContext context)
    {
        int limit = Math.Max(1, context.Commands.RemainingBudget / 2);
        int attempts = 0;
        _acceptedPrices.Clear();
        _acceptedTick = context.CurrentTick;
        bool hasUpgraded = false;
        foreach (var entry in _pending.Values
            .OrderByDescending(pending => pending.Request.Class)
            .ThenBy(pending => pending.Sequence)
            .ToArray())
        {
            ProductionRequest request = entry.Request;
            bool isUpgrade = request.Kind == ProductionRequestKind.Upgrade;
            if (isUpgrade && hasUpgraded)
            {
                continue;
            }

            AiCommandResult? result = isUpgrade
                ? TryUpgrade(context, request)
                : request.Design is PrototypeConfiguration design
                    ? TryProduceDesign(context, request, design)
                    : TryProduce(context, request);
            if (result is not { } attempted)
            {
                continue;
            }

            if (attempted.Accepted)
            {
                _pending.Remove(request.Id);
                _acceptedPrices.Add(ProductionBudget.Price(context.World, request));
            }

            hasUpgraded |= isUpgrade;
            RecordAttempt(context.World, request, entry.Client, attempted);
            entry.Client.OnCommandResult(request.Id, attempted);
            if (++attempts >= limit)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Explains an executed request, and a rejected one only when its rejection status changes.
    /// </summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="request">The attempted request.</param>
    /// <param name="client">The manager that submitted the request.</param>
    /// <param name="result">The command result.</param>
    private void RecordAttempt(AiWorldView world, ProductionRequest request, IProductionOrderClient client,
        AiCommandResult result)
    {
        if (result.Accepted)
        {
            _recordedRejections.Remove(request.Id);
        }
        else if (_recordedRejections.GetValueOrDefault(request.Id, AiCommandStatus.Accepted) == result.Status)
        {
            return;
        }
        else
        {
            _recordedRejections[request.Id] = result.Status;
        }

        Record(world, result.Accepted ? "ExecuteRequest" : "RequestRejected",
            result.Accepted ? "highest class request whose producer and site are ready" : result.Status.ToString(),
            request.Id, request.TargetEntityId, new Dictionary<string, object?>
            {
                ["client"] = client.GetType().Name,
                ["kind"] = request.Kind.ToString(),
                ["definitionId"] = request.DefinitionId,
                ["prototypeConfigurationWord"] = request.Design?.ToConfigurationWord(),
                ["quantity"] = request.Quantity,
                ["class"] = request.Class.ToString(),
                ["status"] = result.Status.ToString(),
            });
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        foreach (var entry in _pending.Values.OrderBy(pending => pending.Sequence))
        {
            entries.Add(State("PendingRequest", new Dictionary<string, object?>
            {
                ["id"] = entry.Request.Id,
                ["client"] = entry.Client.GetType().Name,
                ["kind"] = entry.Request.Kind.ToString(),
                ["definitionId"] = entry.Request.DefinitionId,
                ["quantity"] = entry.Request.Quantity,
                ["class"] = entry.Request.Class.ToString(),
            }));
        }

        foreach ((IProductionOrderClient owner, (BudgetClass budgetClass, int amount)) in _reservations
            .OrderBy(reservation => reservation.Key.GetType().Name, StringComparer.Ordinal))
        {
            entries.Add(State("Reservation", new Dictionary<string, object?>
            {
                ["client"] = owner.GetType().Name,
                ["class"] = budgetClass.ToString(),
                ["amount"] = amount,
            }));
        }
    }

    /// <summary>Attempts one building upgrade when a suitable research building and target exist.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="request">The requested upgrade, optionally of one particular building.</param>
    /// <returns>The command result, or null when the command could not yet be attempted.</returns>
    private static AiCommandResult? TryUpgrade(DecisionContext context, ProductionRequest request) =>
        FindUpgrade(context.World, request) is { } pair
            ? context.Commands.StartUpgrade(pair.Research, pair.Target) : null;

    /// <summary>Finds an operational lab and an eligible target before reserving or issuing an upgrade.</summary>
    private static (Guid Research, Guid Target)? FindUpgrade(AiWorldView world, ProductionRequest request)
    {
        int researchDefinitionId = CampBuildingSet.Resolve(world.Faction).ResearchBuildingDefinitionId;
        AiStructureObservation? research = world.OwnStructureObservations.FirstOrDefault(structure =>
            structure.DefinitionId == researchDefinitionId && structure.State == StructureState.Operational);
        if (research is null)
        {
            return null;
        }

        foreach (AiStructureObservation target in world.OwnStructureObservations)
        {
            if (target.DefinitionId != request.DefinitionId || target.State != StructureState.Operational ||
                request.TargetEntityId is Guid targetId && target.Id != targetId ||
                !world.EvaluateUpgrade(research.Id, target.Id).CanStart)
            {
                continue;
            }

            return (research.Id, target.Id);
        }

        return null;
    }

    /// <summary>Attempts to build a structure or queue units at an eligible producer.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="request">The requested product.</param>
    /// <returns>The command result, or null when no producer or site is ready.</returns>
    private static AiCommandResult? TryProduce(DecisionContext context, ProductionRequest request)
    {
        foreach (AiStructureObservation producer in context.World.FindProducers(request.DefinitionId)
            .OrderBy(producer => RunningOrders(context.World, producer.Id)))
        {
            if (!context.World.CanStart(request.DefinitionId, producer.Id))
            {
                continue;
            }

            if (request.Kind == ProductionRequestKind.Build)
            {
                if (context.Manager<BaseManager>().PrepareSite(context, request.Id, request.DefinitionId,
                    request.TargetEntityId) is not { } position)
                {
                    return null;
                }

                return context.Commands.Build(producer.Id, request.DefinitionId, position);
            }

            return context.Commands.Produce(producer.Id, request.DefinitionId, request.Quantity);
        }

        return null;
    }

    /// <summary>Attempts to queue a prototype design, saving it on a factory first when none holds it.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="request">The requested copies.</param>
    /// <param name="design">The requested design.</param>
    /// <returns>
    /// The command result, or null when no factory is ready or the design was only saved: a saved design shows up in
    /// the next observation, so the request is tried again in the next decision.
    /// </returns>
    private static AiCommandResult? TryProduceDesign(DecisionContext context, ProductionRequest request,
        PrototypeConfiguration design)
    {
        AiWorldView world = context.World;
        foreach (AiStructureObservation factory in world.FindProducers(request.DefinitionId)
            .OrderBy(producer => RunningOrders(world, producer.Id)))
        {
            if (!world.CanStart(request.DefinitionId, factory.Id) ||
                !world.CanSavePrototypeDesign(factory.Id, 0, design))
            {
                continue;
            }

            AiPrototypeDesignObservation? saved = world.OwnPrototypeDesigns.FirstOrDefault(candidate =>
                candidate.FactoryEntityId == factory.Id && candidate.Configuration == design);
            if (saved is not null)
            {
                return context.Commands.StartPrototypeProduct(factory.Id, saved.SlotIndex, request.Quantity);
            }

            context.Commands.SavePrototypeDesign(factory.Id, FindDesignSlot(world, factory.Id), design);
            return null;
        }

        return null;
    }

    /// <summary>Gets the first empty design slot of a factory, or the first slot when all are taken.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="factoryId">The factory receiving the design.</param>
    /// <returns>The zero-based slot.</returns>
    private static int FindDesignSlot(AiWorldView world, Guid factoryId)
    {
        for (int slot = 0; slot < PrototypeDesignStore.SlotCount; slot++)
        {
            if (!world.OwnPrototypeDesigns.Any(design => design.FactoryEntityId == factoryId && design.SlotIndex == slot))
            {
                return slot;
            }
        }

        return 0;
    }

    /// <summary>Counts the product orders a producer is working on.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="producerId">The producer.</param>
    /// <returns>The number of its running product orders.</returns>
    private static int RunningOrders(AiWorldView world, Guid producerId) =>
        world.OwnOrders.Count(order => order.Kind == ProductionOrderKind.Product && order.ProducerEntityId == producerId);
}
