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
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Adds a second vehicle or infantry factory when the only one is busy most of the time.</summary>
/// <remarks>
/// A factory shares its build rate among its orders, so a busy factory limits what the army can spend however much
/// money waits. When the only factory of a kind ran a product order in at least <see cref="BusyPercent"/> of the
/// decisions of the last <see cref="WindowTicks"/>, and the resources free in <see cref="BudgetClass.Army"/> pay for
/// another, a second one is built in that class. There are at most <see cref="MaximumFactories"/> of each kind; a lost
/// second factory comes back the same way, not through the camp standard. The technology then raises the new factory
/// to the level of the first.
/// </remarks>
internal sealed class ProductionCapacity : IProductionOrderClient
{
    /// <summary>The most factories of one kind.</summary>
    internal const int MaximumFactories = 2;

    /// <summary>The share of decisions in which the factory has to be busy, in percent.</summary>
    private const int BusyPercent = 80;

    /// <summary>The period over which the factory's work is measured: two minutes.</summary>
    private const int WindowTicks = 2 * 60 * GameRules.TicksPerSecond;

    /// <summary>Whether the only factory of a kind was busy, per decision of the window, by factory definition.</summary>
    private readonly Dictionary<int, Queue<(int Tick, bool IsBusy)>> _samples = [];

    /// <summary>The tick of the first sample since the window last restarted, by factory definition.</summary>
    private readonly Dictionary<int, int> _windowStarts = [];

    /// <summary>The factory request not yet carried out, or null.</summary>
    private ProductionRequest? _pendingRequest;

    /// <summary>The request the game accepted, before its construction site appears among the observations.</summary>
    private Guid? _acceptedRequestId;

    /// <summary>Measures the factories and requests a second one while the first is busy.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="mayBuild">Whether no threat makes production urgent.</param>
    internal void Update(DecisionContext context, CampBuildingSet camp, bool mayBuild)
    {
        AiWorldView world = context.World;
        int[] kinds = [camp.VehicleFactoryDefinitionId, camp.InfantryFactoryDefinitionId];
        foreach (int factoryDefinitionId in kinds)
        {
            Sample(world, factoryDefinitionId);
        }

        ProductionManager production = context.Manager<ProductionManager>();
        if (_acceptedRequestId is Guid accepted && _pendingRequest?.Id == accepted)
        {
            // The construction site shows up a few ticks later; until then a new request would build a third factory.
            _pendingRequest = null;
            _acceptedRequestId = null;
            return;
        }

        // A request once made stays while its factory is busy, so that it does not flicker with the free resources.
        int freeResources = production.FreeResources(world, BudgetClass.Army);
        int? wanted = null;
        foreach (int kind in kinds)
        {
            if (mayBuild && wanted is null && BusyShare(world, kind) >= BusyPercent && world.CanStart(kind) &&
                (_pendingRequest?.DefinitionId == kind || ProductionBudget.Price(world, kind) <= freeResources))
            {
                wanted = kind;
            }
        }
        if (_pendingRequest is not null && _pendingRequest.DefinitionId != wanted)
        {
            production.Cancel(_pendingRequest.Id);
            _pendingRequest = null;
        }

        if (wanted is not int factory)
        {
            return;
        }

        if (_pendingRequest is null)
        {
            _pendingRequest = new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Build, factory,
                Class: BudgetClass.Army);
            world.Decisions.Record(nameof(StrategyManager), "RequestFactory",
                "the only factory of its kind was busy most of the last two minutes", _pendingRequest.Id,
                values: new Dictionary<string, object?>
                {
                    ["definitionId"] = factory,
                    ["busyPercent"] = BusyShare(world, factory),
                    ["freeResources"] = freeResources,
                });
        }

        production.Submit(_pendingRequest, this);
    }

    /// <summary>Records whether the only factory of a kind is busy, and restarts the window otherwise.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="factoryDefinitionId">The kind of factory.</param>
    private void Sample(AiWorldView world, int factoryDefinitionId)
    {
        Queue<(int Tick, bool IsBusy)> samples = _samples.TryGetValue(factoryDefinitionId, out var existing)
            ? existing
            : _samples[factoryDefinitionId] = new Queue<(int Tick, bool IsBusy)>();
        AiStructureObservation[] factories = [.. world.OwnStructureObservations.Where(structure =>
            structure.DefinitionId == factoryDefinitionId &&
            structure.State is not (StructureState.Destroying or StructureState.Recycling))];
        bool isOrdered = world.OwnOrders.Any(order =>
            order.Kind == ProductionOrderKind.Product && order.DefinitionId == factoryDefinitionId);
        if (factories.Length != 1 || factories[0].State != StructureState.Operational || isOrdered)
        {
            samples.Clear();
            _windowStarts.Remove(factoryDefinitionId);
            return;
        }

        bool isBusy = world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.Product &&
            order.ProducerEntityId == factories[0].Id && !order.IsPaused);
        samples.Enqueue((world.CurrentTick, isBusy));
        _windowStarts.TryAdd(factoryDefinitionId, world.CurrentTick);
        while (samples.Peek().Tick < world.CurrentTick - WindowTicks)
        {
            samples.Dequeue();
        }
    }

    /// <summary>Gets how busy the only factory of a kind was over a full window.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="factoryDefinitionId">The kind of factory.</param>
    /// <returns>The busy share in percent, or zero while the window is not full.</returns>
    private int BusyShare(AiWorldView world, int factoryDefinitionId)
    {
        Queue<(int Tick, bool IsBusy)> samples = _samples[factoryDefinitionId];
        if (!_windowStarts.TryGetValue(factoryDefinitionId, out int start) || world.CurrentTick - start < WindowTicks)
        {
            return 0;
        }

        return samples.Count(sample => sample.IsBusy) * 100 / samples.Count;
    }

    /// <inheritdoc/>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (result.Accepted && _pendingRequest?.Id == requestId)
        {
            _acceptedRequestId = requestId;
        }
    }
}
