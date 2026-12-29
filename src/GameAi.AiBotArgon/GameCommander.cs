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

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Managers.Base;
using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Maintenance;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Scout;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.AiBotArgon.Managers.Supply;
using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;
using GameCoreLib.Map;
using GameCoreLib.Ai.Support;

namespace GameAi.AiBotArgon;

/// <summary>
/// Owns the world model and runs every manager once per decision, with strategy first.
/// </summary>
/// <remarks>
/// The commander makes exactly one decision itself: who runs before whom. That is not a detail.
/// A manager running earlier can commit resources or claim units that a later one then no longer
/// sees, so the sequence encodes a priority that no parameter can override. It is therefore
/// chosen deliberately and documented here rather than emerging from the order of a field list.
/// <para>
/// Opening prepares before the other managers so the camp site is available to the base manager.
/// During decisions, strategy starts the opening first. The other managers then handle construction,
/// buildings, and units in their assigned order.
/// </para>
/// <list type="number">
/// <item><description><see cref="StrategyManager"/> starts the opening and decides where the army gathers and what it attacks.</description></item>
/// <item><description><see cref="OpeningManager"/> chooses the camp site, deploys the starting vehicles, and directs camp construction.</description></item>
/// <item><description><see cref="SupplyManager"/> funds the match before anyone can spend.</description></item>
/// <item><description><see cref="ProductionManager"/> turns opening orders into queued orders.</description></item>
/// <item><description><see cref="BaseManager"/> places the structures those orders started.</description></item>
/// <item><description><see cref="MaintenanceManager"/> repairs with what construction left over.</description></item>
/// <item><description><see cref="ScoutManager"/> reserves its explorers before the squads form.</description></item>
/// <item><description><see cref="CampDefenseManager"/> handles camp defense before general combat.</description></item>
/// <item><description><see cref="CombatManager"/> produces the army and commands it with the camp's surplus.</description></item>
/// </list>
/// </remarks>
public sealed class GameCommander
{
    private readonly WorldModel _worldModel;

    /// <summary>The opening manager prepared before strategy and updated after it.</summary>
    private readonly OpeningManager _opening;

    private readonly GameManager[] _managers;

    /// <summary>The time of the world model update and of every manager, measured while the match is recorded.</summary>
    private readonly DecisionTiming _timing;

    /// <summary>Gets the knowledge shared by every manager and retained for the whole match.</summary>
    public WorldModel WorldModel => _worldModel;

    /// <summary>Gets the managers in decision order, with strategy first.</summary>
    public IReadOnlyList<GameManager> Managers => _managers;

    /// <summary>Gets the settings read from the configuration identifier of the lobby slot.</summary>
    public ArgonConfiguration Configuration
    {
        get;
    }

    /// <summary>Gets the controlled player slot.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the start position of every participating slot by player, including this one.</summary>
    /// <remarks>
    /// A human reads these off the map preview in the lobby, so they are no fog bypass. They tell where to look
    /// for the enemy before any enemy has been seen.
    /// </remarks>
    public IReadOnlyDictionary<int, StartPosition> StartPositions
    {
        get;
    }

    /// <summary>Creates the commander and its managers once for one player and one match.</summary>
    /// <param name="setup">The lobby slot this commander controls, with its seed and the start positions.</param>
    /// <param name="configuration">The settings of this player.</param>
    /// <param name="hasFullVision">Whether the player sees the whole map regardless of the fog of war.</param>
    public GameCommander(AiPlayerSetup setup, ArgonConfiguration configuration, bool hasFullVision = true)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(configuration);
        Configuration = configuration;
        PlayerId = setup.PlayerId;
        StartPositions = setup.StartPositions;
        _worldModel = new WorldModel(setup.StartPositions, hasFullVision);
        SkillHandicap handicap = SkillHandicap.For(setup.Skill);
        _opening = new OpeningManager(setup.RandomSeed, handicap.MaximumTankersPerRoute);
        _managers =
        [
            new StrategyManager(configuration, handicap),
            _opening,
            new SupplyManager(handicap.MaximumTankersPerRoute),
            new ProductionManager(),
            new BaseManager(),
            new MaintenanceManager(),
            new ScoutManager(),
            new CampDefenseManager(),
            new CombatManager(handicap.MaximumArmyUnits, handicap.EarliestAttackTicks),
        ];
        _timing = new DecisionTiming(["WorldModel", .. _managers.Select(manager => manager.Name)]);
    }

    /// <summary>
    /// Captures the first observation, prepares opening before strategy and the remaining managers, and hands
    /// the opening's terrain regions to the world model.
    /// </summary>
    /// <param name="world">The world view of the preparation, which is not retained.</param>
    public void Prepare(AiWorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _worldModel.Update(world);
        PreparationContext context = new(world, _worldModel, _managers);
        _opening.Prepare(context);
        if (_opening.Regions is { } regions)
        {
            _worldModel.UseRegions(regions, world);
        }

        foreach (GameManager manager in _managers)
        {
            if (manager != _opening)
            {
                manager.Prepare(context);
            }
        }
    }

    /// <summary>
    /// Updates the shared knowledge and then runs every manager against the same facts, measuring each step while
    /// the match is recorded.
    /// </summary>
    /// <param name="world">The world view of the current decision, which is not retained.</param>
    /// <param name="commands">The command issuer of the current decision, which is not retained.</param>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commands);
        DecisionTiming? timing = world.Decisions.IsEnabled ? _timing : null;
        timing?.Start();
        AiAlliances.AnswerOffers(world, commands);
        _worldModel.Update(world);
        timing?.EndPart(0);

        DecisionContext context = new(world, commands, _worldModel, _managers);
        for (int index = 0; index < _managers.Length; index++)
        {
            timing?.NoteBudget(index + 1, commands.RemainingBudget);
            _managers[index].Decide(context);
            timing?.EndPart(index + 1);
        }

        timing?.Finish(world.Decisions);
    }

    /// <summary>Describes the derived knowledge of the world model and the published state of every manager.</summary>
    /// <returns>
    /// The facts of the world model, then those of all managers in decision order, then the decision times.
    /// </returns>
    public IReadOnlyList<AiStateEntry> DescribeState()
    {
        var entries = new List<AiStateEntry>();
        _worldModel.DescribeState(entries);
        foreach (GameManager manager in _managers)
        {
            manager.DescribeState(entries);
        }

        _timing.DescribeState(entries);
        return entries;
    }
}
