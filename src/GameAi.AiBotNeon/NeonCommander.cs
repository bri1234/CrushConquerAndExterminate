using GameAi.AiBotNeon.Placement;
using GameAi.AiBotNeon.Exploration;
/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotNeon.Managers;
using GameAi.AiBotNeon.Managers.Demand;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Gathering;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Strategy;
using GameCoreLib.Ai;
using GameAi.EconomyModel;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Air;
using GameCoreLib.Ai.Support;

namespace GameAi.AiBotNeon;

/// <summary>Owns one player's managers and runs them in a fixed order for the complete match.</summary>
/// <remarks>
/// Opening precedes demand, optional exploration and air missions, strategy, economy, optional combat and gathering. Managers receive borrowed world access only
/// for the current call. Opening deploys the starting vehicles before economic spending begins.
/// </remarks>
public sealed class NeonCommander
{
    private readonly NeonBuildingPlacement _placement;
    private readonly PlacementController? _neuralPlacement;
    private readonly Func<Guid, bool> _rallyReserved;

    /// <summary>Gets the managers in preparation and decision order.</summary>
    public IReadOnlyList<GameManager> Managers { get; }

    /// <summary>Creates independent managers sharing the player's camp plan and demand snapshot.</summary>
    /// <param name="randomSeed">The seed choosing among similarly rated headquarters sites.</param>
    /// <param name="decisionIntervalTicks">The actual decision interval used by the player.</param>
    public NeonCommander(int randomSeed, int decisionIntervalTicks = GameCoreLib.GameRules.TicksPerSecond,
        NeuralEconomyModel? economyModel = null, IStrategyPolicy? strategyPolicy = null, NeuralCombatModel? combatModel = null, NeuralCompositionModel? compositionModel = null, NeuralExplorationModel? explorationModel = null, NeuralPlacementModel? placementModel = null)
    {
        var opening = new OpeningManager(randomSeed, placementModel is null ? null : new PlacementController(placementModel));
        var demand = new DemandManager();
        var economy = new EconomyManager(opening, demand, decisionIntervalTicks, economyModel);
        _placement = economy.Placement;
        BunkerManager? bunker = null;
        /// <summary>Gives opening and active construction clearance priority over military orders.</summary>
        bool Reserved(Guid id) => opening.UnitsClearingHeadquartersSite.Contains(id) || economy.Placement.ClearingUnitIds.Contains(id) || bunker?.IsReserved(id) == true;
        var knowledge = explorationModel is null ? null : new EnemyKnowledge();
        AirMissionManager? air = null;
        var exploration = explorationModel is null ? null : new ExplorationManager(explorationModel, knowledge!,
            id => Reserved(id) || air?.ClaimedUnits.Contains(id) == true, compositionModel?.Motorized == true);
        economy.Placement.IsReserved = id => opening.UnitsClearingHeadquartersSite.Contains(id) || exploration?.ClaimedUnits.Contains(id) == true || air?.ClaimedUnits.Contains(id) == true || bunker?.IsReserved(id) == true;
        /// <summary>Reserves the scout before combat and gathering choose their members.</summary>
        bool ScoutReserved(Guid id) => Reserved(id) || exploration?.ClaimedUnits.Contains(id) == true;
        air = combatModel is null ? null : new AirMissionManager(combatModel, ScoutReserved, exploration);
        bunker = combatModel is null ? null : new BunkerManager(id => opening.UnitsClearingHeadquartersSite.Contains(id) ||
            economy.Placement.ClearingUnitIds.Contains(id) || exploration?.ClaimedUnits.Contains(id) == true || air?.ClaimedUnits.Contains(id) == true);
        /// <summary>Preserves active air missions across ordinary combat, repair and rally decisions.</summary>
        bool MissionReserved(Guid id) => ScoutReserved(id) || air?.ClaimedUnits.Contains(id) == true;
        _neuralPlacement = opening.Placement;
        _rallyReserved = MissionReserved;
        var combat = combatModel is null ? null : new CombatManager(combatModel, MissionReserved, knowledge, opening.Placement);
        if (exploration is not null) exploration.RouteHistory = combat?.Learning.Memory;
        if (air is not null) air.RouteHistory = combat?.Learning.Memory;
        var gathering = new GatheringManager(id => MissionReserved(id) || combat?.ClaimedUnits.Contains(id) == true, opening.Placement);
        var managers = new List<GameManager> { opening, demand };
        if (exploration is not null) managers.Add(exploration);
        if (air is not null) managers.Add(air);
        if (bunker is not null) managers.Add(bunker);
        managers.Add(new StrategyManager(demand, strategyPolicy, compositionModel, exploration, air, bunker));
        economy.UseSpatialSourcePermissions = exploration is not null;
        if (exploration is not null) economy.ExpansionCommitted = exploration.CommitSource;
        managers.Add(economy);
        if (combat is not null) managers.Add(combat);
        managers.Add(gathering);
        Managers = managers.AsReadOnly();
    }

    /// <summary>Prepares each manager before the first decision, including when a match is resumed.</summary>
    /// <param name="world">The world view borrowed for this preparation.</param>
    public void Prepare(AiWorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);

        foreach (GameManager manager in Managers)
        {
            manager.Prepare(world);
        }
    }

    /// <summary>Runs each manager once against the world view and command budget of this decision.</summary>
    /// <param name="world">The world view borrowed for this decision.</param>
    /// <param name="commands">The command issuer borrowed for this decision.</param>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commands);

        AiAlliances.AnswerOffers(world, commands);
        _neuralPlacement?.Learning.Observe(world, _rallyReserved);
        foreach (GameManager manager in Managers)
        {
            if (manager is ExplorationManager) _placement.ClearBeforeScouting(world, commands);
            manager.Decide(world, commands);
        }
    }

    /// <summary>Collects the managers' published state without changing their decisions.</summary>
    /// <returns>The current diagnostic state of the managers.</returns>
    public IReadOnlyList<AiStateEntry> DescribeState()
    {
        var entries = new List<AiStateEntry>();
        foreach (GameManager manager in Managers)
        {
            manager.DescribeState(entries);
        }

        if (_neuralPlacement is not null)
            entries.Add(new(nameof(RallyLearning), "RallyExperience", new Dictionary<string, object?>
            {
                ["enabled"] = _neuralPlacement.Learning.Enabled,
                ["outcomes"] = _neuralPlacement.Learning.Outcomes,
                ["pending"] = _neuralPlacement.Learning.PendingCount,
            }));

        return entries.AsReadOnly();
    }
}
