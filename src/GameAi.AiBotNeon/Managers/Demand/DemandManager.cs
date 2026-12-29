/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameAi.AiBotNeon.Strategy;

namespace GameAi.AiBotNeon.Managers.Demand;

/// <summary>Publishes complete strategic demand, with an explicit external override for tests and other hosts.</summary>
public sealed partial class DemandManager : GameManager
{
    /// <summary>The default living-infantry target, within the range exercised during headless training.</summary>
    public const int DefaultInfantryTarget = 60;
    private static readonly Guid InfantryGoalId = new("921cf099-0333-45a4-bcf6-e2084acac7e4");
    private EconomyDemand _defaultDemand = EconomyDemand.Empty;
    private EconomyDemand? _publishedDemand;

    /// <summary>Gets the complete demand snapshot consumed by the economy manager.</summary>
    public EconomyDemand Demand => _publishedDemand ?? _defaultDemand;

    /// <summary>Gets strategy funds protected from new commitments; already accepted queues keep their reservations.</summary>
    public long ResourceReserve { get; private set; }

    /// <summary>Gets whether an external publisher has suspended automatic strategy updates.</summary>
    public bool HasExternalDemand { get; private set; }

    /// <summary>Gets optional source restrictions for new extraction; null retains the adapter's visible-source rules.</summary>
    public IReadOnlySet<Guid>? AllowedExpansionSourceIds { get; private set; }

    /// <summary>Replaces the default demand, including withdrawing all goals with an empty snapshot.</summary>
    public void Publish(EconomyDemand demand, long resourceReserve = 0)
    {
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentOutOfRangeException.ThrowIfNegative(resourceReserve);
        _publishedDemand = demand;
        ResourceReserve = resourceReserve;
        AllowedExpansionSourceIds = null;
        HasExternalDemand = true;
    }

    /// <summary>Publishes the automatic controller's result while preserving explicit external ownership.</summary>
    public void PublishStrategy(StrategyPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (HasExternalDemand)
        {
            return;
        }
        _publishedDemand = plan.Demand;
        ResourceReserve = plan.ResourceReserve;
        AllowedExpansionSourceIds = plan.AllowedExpansionSourceIds;
    }

    /// <summary>Returns demand ownership to the automatic controller on its next decision.</summary>
    public void ResumeAutomaticStrategy() => HasExternalDemand = false;

    /// <inheritdoc/>
    protected override void OnPrepare(AiWorldView world)
    {
        EconomyDefinitions definitions = GameEconomyDefinitions.Capture(world);
        int infantry = definitions.Roles[BuildOrderRoles.InfantryType1];
        _defaultDemand = new([new EconomyUnitGoal(InfantryGoalId, infantry, DefaultInfantryTarget)]);
    }

    /// <inheritdoc/>
    protected override void OnDecide(AiWorldView world, AiCommandIssuer commands)
    {
    }
}
