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

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Supply;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer.Lobby;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>
/// Starts the opening, sets the desired size of the oil economy, and decides where the army gathers and when it
/// attacks which target.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><b>Phase:</b> the opening lasts until <see cref="OpeningManager.IsHandedOver"/>, that is until
/// its goals are complete or it has lasted 20 min, or with <see cref="PutsArmyFirst"/> until the opening's first
/// delivery; build-up follows until the first attack, pressure from then on.
/// The endgame begins when an enemy is not eliminated but neither a structure of it nor an occupied or unknown enemy
/// start is known.</description></item>
/// <item><description><b>Rally:</b> after the opening the army gathers toward the best attack candidate of the
/// nearest enemy (<see cref="AttackDecision.RallyCandidate"/>), or toward the nearest enemy start that is occupied or
/// still unknown. The rally stays while it remains a candidate, so that the staging point does not
/// wander.</description></item>
/// <item><description><b>Attack:</b> <see cref="AttackDecision"/> approves a target among those the army beats with
/// the superiority, by the forecast trade of a sortie against it (<see cref="SortieForecast"/>): it has to reach
/// <see cref="BalancedRequiredLogTrade"/>, shifted by the configuration, as corrected by the sorties of the match
/// against its owner (<see cref="SortieCalibration"/>), and the army waits while the projection a minute ahead
/// (<see cref="SortieTiming"/>) promises a clearly better trade, unless it is full. The approval lasts until the
/// combat manager reports the end of the sortie; it is withdrawn when the squad has not departed within
/// <see cref="DepartureTimeoutTicks"/>, when the target is no candidate any more before the squad departs, or when
/// the camp recalls its units or lacks defenders against a threat. A skill level below Extreme may approve no attack
/// before a given time (<see cref="SkillHandicap.EarliestAttackTicks"/>).</description></item>
/// <item><description><b>Allies:</b> while its own camp is not threatened, the army helps an allied camp under
/// attack once it matches the attackers. With <c>AllyWin</c>, it attacks, among the places it beats, the one nearest
/// to the allied army (<see cref="AllySupport"/>).</description></item>
/// <item><description><b>Configuration:</b> the attack priority sets the superiority: 1.2 for <c>aggressive</c>,
/// 1.5 for <c>balanced</c> and 2.0 for <c>defensive</c>, interpolated in between. An attack priority beyond the
/// defense priority forms the army from the opening's first delivery instead of the hand-over and gives it the money
/// of one of the camp's two long-range towers (<see cref="PutsArmyFirst"/>). The defense priority beyond the attack
/// priority adds up to one defender to the minimum of every camp approach and raises the army's fewest units for an
/// attack up to the full army (<see cref="MinimumAttackUnits"/>). The economy priority beyond both adds up to one oil
/// route, builds it before the other routes have all their tankers (<see cref="ExpandsEarly"/>) and takes sources a
/// third farther from the camp (<see cref="SourceRouteCost"/>).</description></item>
/// <item><description><b>Lost camp:</b> without a structure and without a mobile headquarters the player can neither
/// produce nor rebuild (<see cref="IsCampLost"/>). The camp defense then hands every unit to the army, and the army
/// attacks the nearest enemy at once and fights without retreating (<see cref="Combat.Squad.MayRetreat"/>).
/// </description></item>
/// <item><description><b>Oil routes:</b> two once the opening's first route delivers, three from the first attack, or
/// from <see cref="ThirdRouteTicks"/> on once the army has <see cref="AttackDecision.FullArmyUnits"/> units
/// (<see cref="DesiredOilRoutes"/>), at most as many as the skill level allows (<see cref="SkillHandicap"/>).
/// </description></item>
/// <item><description><b>Build-up:</b> once the opening's goals are complete, <see cref="CampStandard"/> rebuilds
/// what the opening built, <see cref="ProductionCapacity"/> adds a second factory of a kind whose only one is busy,
/// and <see cref="TechnologyUpgrades"/> chooses the next building upgrade. Before, they would request the same
/// buildings and levels as the opening's open goals.</description></item>
/// </list>
/// </remarks>
public sealed class StrategyManager : GameManager
{
    /// <summary>How many chosen places a decision checks for towers along their routes.</summary>
    private const int MaximumRouteChecks = 3;

    /// <summary>The superiority when attack and defense weigh the same.</summary>
    /// <remarks>
    /// The squad's retreat ratio (<see cref="Squad.RetreatRatio"/>). Against Helium at Extreme the sorties approved
    /// below 2.25 times the defense cleared 1 of 87 targets and destroyed 0.55 of the value they lost. A superiority of
    /// 2.25 did not help, though: the sorties just above it destroyed 0.79 of what they lost. Armies that never
    /// reached it waited at their limit instead, and 38 instead of 42 of 90 runs were won. The threshold is not the
    /// cause, the estimate is: whatever the threshold, the army departs as soon as it barely passes it.
    /// </remarks>
    private const double BalancedSuperiority = 1.5;

    /// <summary>How much an attack priority above the defense priority lowers the superiority, at most.</summary>
    private const double AggressiveReduction = 0.3;

    /// <summary>How much a defense priority above the attack priority raises the superiority, at most.</summary>
    private const double DefensiveIncrease = 0.5;

    /// <summary>How long an approved attack waits for the squad to depart: one minute.</summary>
    private const int DepartureTimeoutTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>The logarithmic trade a sortie of the balanced configuration has to be forecast, about 0.6.</summary>
    /// <remarks>
    /// Of the 437 recorded sorties the forecast was fitted on, the 111 forecast below it destroyed 0.54 of the value
    /// they lost and cleared one target, the next 94 up to zero 0.69 times, those above twice and more. Argon earns
    /// half as much again as Helium, so a sortie that trades 0.7 costs both about the same share of their income; the
    /// threshold leaves out only the clearly losing ones.
    /// </remarks>
    private const double BalancedRequiredLogTrade = -0.5;

    /// <summary>How much better, as a logarithmic trade, a sortie a minute later must be forecast for the army to wait.</summary>
    private const double WaitMargin = 0.25;

    /// <summary>How much worse, as a logarithmic trade, a sortie a minute later must be forecast to count as falling behind.</summary>
    private const double FallingBehindMargin = 0.1;

    /// <summary>How much lower a trade the army accepts now when it falls behind, as a logarithmic trade.</summary>
    private const double FallingBehindAllowance = 0.2;

    /// <summary>The time from which the third oil route follows a full army also without an attack: 20 min.</summary>
    private const int ThirdRouteTicks = 20 * 60 * GameRules.TicksPerSecond;

    private readonly AttackDecision _attack;
    private readonly CounterAttackWindow _pursuit = new();
    private readonly ProductionCapacity _capacity = new();
    private readonly TechnologyUpgrades _technology;
    private readonly SkillHandicap _handicap;
    private readonly PowerDeliveries _deliveries = new();
    private CampBuildingSet? _camp;
    private CampStandard? _standard;
    private int _approvalTick;
    private bool _hasAttacked;

    /// <summary>Whether the army was full after <see cref="ThirdRouteTicks"/>, which brings the third route.</summary>
    private bool _hadFullArmyLate;
    private int _armyPower;

    /// <summary>The army of the current decision, which every attack place is compared with.</summary>
    private CombatForce _armyForce = new();
    private int _armyUnits;

    /// <summary>The corrections of the sortie forecast per enemy from the sorties of the match.</summary>
    private readonly SortieCalibration _calibration = new();

    /// <summary>The growth of the army and of the places' defenses.</summary>
    private readonly SortieTiming _timing = new();

    /// <summary>The approved target with its owner and the uncorrected forecast, until its sortie ends.</summary>
    private (Point Tile, int OwnerId, double Forecast)? _approvedForecast;

    /// <summary>Creates the strategy for one player.</summary>
    /// <param name="configuration">The priorities of defense, attack and economy.</param>
    /// <param name="handicap">What the skill level leaves out.</param>
    public StrategyManager(ArgonConfiguration configuration, SkillHandicap handicap)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(handicap);
        _handicap = handicap;
        _technology = new TechnologyUpgrades(handicap.MaximumUpgradeLevel);
        double lean = configuration.Attack - configuration.Defense;
        Superiority = lean >= 0
            ? BalancedSuperiority - AggressiveReduction * lean
            : BalancedSuperiority - DefensiveIncrease * lean;
        PutsArmyFirst = Math.Round(Math.Max(0, lean), MidpointRounding.AwayFromZero) >= 1;
        ExtraAreaMinimum = (int)Math.Round(Math.Max(0, -lean), MidpointRounding.AwayFromZero);
        MinimumAttackUnits = AttackDecision.MinimumUnits + (int)Math.Round(
            (AttackDecision.FullArmyUnits - AttackDecision.MinimumUnits) * Math.Max(0, -lean),
            MidpointRounding.AwayFromZero);
        double economyLean = configuration.Economy - Math.Max(configuration.Defense, configuration.Attack);
        ExtraOilRoutes = (int)Math.Round(Math.Max(0, economyLean), MidpointRounding.AwayFromZero);
        _attack = new AttackDecision(handicap.MaximumArmyUnits, MinimumAttackUnits);
    }

    /// <summary>Gets the number of supplied oil sources the strategy wants.</summary>
    internal int DesiredOilRoutes { get; private set; } = 1;

    /// <summary>Gets the stage of the match.</summary>
    internal GamePhase Phase { get; private set; } = GamePhase.Opening;

    /// <summary>Gets the tile toward which the army gathers, or null while it does not form.</summary>
    internal Point? RallyTarget { get; private set; }

    /// <summary>Gets the approved attack target, or null while the army waits.</summary>
    internal Point? AttackTarget { get; private set; }

    /// <summary>Gets whether the player has neither a structure nor a mobile headquarters, so nothing is left to defend.</summary>
    internal bool IsCampLost { get; private set; }

    /// <summary>Gets how many times the defense at the target the army's strength has to reach.</summary>
    internal double Superiority { get; }

    /// <summary>
    /// Gets whether the army comes before the camp's towers: it forms and attacks from the opening's first delivery,
    /// before the hand-over, and the camp keeps one long-range tower instead of two (<see cref="LongRangeTowers"/>).
    /// </summary>
    /// <remarks>
    /// With the A10 build the presets attacked first at the same median time, 22:40 to 22:43 against Helium, because
    /// the first attack mostly hits an undefended place with the fewest units; that time is set by when the army gets
    /// its first units, not by the superiority. Forming the army early was not enough either: the opening's and the
    /// standard's buildings took every resource until about 20 min, and in the first B6 calibration the army got its
    /// first unit no earlier than before. A tower costs 1200, more than a minute of income. Without both towers the
    /// army attacked first two minutes earlier, but Helium's attack at about 20 min destroyed four more camps of the
    /// 24 calibration runs, before their army had attacked.
    /// </remarks>
    internal bool PutsArmyFirst { get; }

    /// <summary>Gets the long-range towers the opening builds and the camp standard keeps: one when the army comes
    /// first, otherwise two.</summary>
    internal int LongRangeTowers => PutsArmyFirst ? 1 : 2;

    /// <summary>Gets the defenders added to the minimum of every camp approach.</summary>
    internal int ExtraAreaMinimum { get; }

    /// <summary>Gets the fewest units with which the army attacks, from <see cref="AttackDecision.MinimumUnits"/> up to
    /// <see cref="AttackDecision.FullArmyUnits"/>.</summary>
    internal int MinimumAttackUnits { get; }

    /// <summary>Gets the oil routes added to the phase's number, from the economy priority.</summary>
    internal int ExtraOilRoutes { get; }

    /// <summary>Gets whether a new route is built while the other routes still wait for tankers.</summary>
    /// <remarks>
    /// Without it the third route waited for the fifth tanker of a long second route, which the factory delivered one
    /// every three minutes; most players then had their third route after 24 min or never. Most camps have only two
    /// sources within the ordinary route limit, so the extra route takes farther sources
    /// (<see cref="SourceRouteCost"/>); outposts for it cost more strength than they earned
    /// (<see cref="Supply.SupplyManager"/>).
    /// </remarks>
    internal bool ExpandsEarly => ExtraOilRoutes > 0;

    /// <summary>Gets the maximum route cost from the camp to the source of a new extractor.</summary>
    /// <remarks>
    /// A configuration that expands early accepts a third more
    /// (<see cref="Supply.SupplyManager.LongSourceRouteCost"/>). With the ordinary limit, the economy preset had a
    /// third extractor in no more of 90 players against Helium than <c>balanced</c> (33) and earned the same in 44 of
    /// 69 players after 30 min; with the longer one, 46 players had a third extractor, and it earned 7.7 % more
    /// between 30 and 40 min (more in 19 players, less in 8).
    /// </remarks>
    internal int SourceRouteCost =>
        ExpandsEarly ? Supply.SupplyManager.LongSourceRouteCost : Supply.SupplyManager.MaximumSourceRouteCost;

    /// <inheritdoc/>
    protected override void OnPrepare(PreparationContext context)
    {
        _camp = CampBuildingSet.Resolve(context.World.Faction);
        _standard = new CampStandard(_camp, context.Manager<OpeningManager>().LostBuildings, LongRangeTowers);
    }

    /// <inheritdoc/>
    protected override void OnDecide(DecisionContext context)
    {
        var openingManager = context.Manager<OpeningManager>();
        _deliveries.Update(context.World);
        UpdateCampLost(context.World);

        if (!openingManager.IsCompleted && !openingManager.IsStarted)
        {
            openingManager.Start();
        }

        UpdateDesiredOilRoutes(context, openingManager);
        if (!openingManager.IsHandedOver && !(PutsArmyFirst && openingManager.IsEconomyComplete))
        {
            return;
        }

        AiMobileObservation[] army = Army(context);
        _armyForce = CombatForce.Of(army);
        _armyUnits = army.Length;
        _armyPower = CombatForce.Compare(_armyForce, new CombatForce()).Own;
        _attack.Observe(context.CurrentTick, AttackDecision.DefendingArmies(context),
            AttackDecision.RateDefendingArmies(context, _armyForce, _armyPower));
        EndSortie(context);

        Point home = openingManager.Site?.HeadquartersAnchor ?? Point.Zero;
        _attack.MeasureReach(context.World, Pathfinders(context, army));
        CampDefenseManager defense = context.Manager<CampDefenseManager>();
        _pursuit.Observe(context.CurrentTick, defense.ActiveThreats.Values.SelectMany(threat => threat.VisibleEnemies)
            .Where(unit => !unit.IsAirborne && CombatPower.Of(unit, false) > 0)
            .Select(unit => (unit.Id, unit.OwnerId)), context.World.ObservedDestroyedEntityIds);
        List<AttackCandidate> candidates = [.. _attack.FindCandidates(context, home, _armyForce, _armyPower)];
        AttackCandidate? ally = defense.IsThreatened
            ? null
            : AllySupport.FindAllyUnderAttack(context, home, _armyForce, _armyPower);
        if (ally is not null && !_attack.IsOnGround(context, ally.Tile))
        {
            ally = null;
        }

        if (ally is not null)
        {
            candidates.Add(ally);
        }

        _timing.Observe(context.CurrentTick, _armyPower, candidates);
        WithdrawStaleApproval(context, candidates);
        if (AttackTarget is null && !defense.IsRecalling && !defense.LacksDefenders &&
            context.CurrentTick >= _handicap.EarliestAttackTicks)
        {
            Approve(context, candidates, ally);
        }

        UpdateRally(context, candidates, home);
        UpdatePhase(context, openingManager);
        if (openingManager.IsCompleted)
        {
            BuildUp(context, home);
        }
    }

    /// <summary>Sets the number of oil routes the phase wants.</summary>
    /// <remarks>
    /// One route until the opening's first route delivers, then two until the first attack, and three from then on.
    /// After <see cref="ThirdRouteTicks"/> an army of <see cref="AttackDecision.FullArmyUnits"/> units brings the third
    /// route without an attack, and it stays when the camp takes the army back. The economy priority beyond defense
    /// and attack adds up to one route in every phase. Every route has a power station of its own, so the routes never
    /// exceed the four power stations the game allows. A third route from the start of the build-up delayed the first
    /// attack by minutes against Helium, because route parts come before the army; waiting for the first attack alone
    /// left a camp that never attacked with two routes for the rest of the match. A camp without a full army after
    /// 20 min is under pressure, and the route's parts would come before its defenders. A skill level below Extreme
    /// allows fewer routes (<see cref="SkillHandicap.MaximumOilRoutes"/>).
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="opening">The opening manager.</param>
    private void UpdateDesiredOilRoutes(DecisionContext context, OpeningManager opening)
    {
        _hadFullArmyLate |= context.CurrentTick >= ThirdRouteTicks && _armyUnits >= AttackDecision.FullArmyUnits;
        int? stationLimit = _camp is null ? null : BuildingCountLimitPolicy.GetMaximumCount(_camp.PowerStationDefinitionId);
        (int routes, string reason) = OilRouteDemand.Evaluate(opening.IsEconomyComplete, _hasAttacked,
            _hadFullArmyLate, ExtraOilRoutes, opening.IsEconomyComplete && context.Manager<SupplyManager>().NeedsReplacement,
            stationLimit, _handicap.MaximumOilRoutes);

        if (routes != DesiredOilRoutes)
        {
            Record(context.World, "DesiredOilRoutes", reason,
                values: new Dictionary<string, object?>
                {
                    ["routes"] = routes,
                    ["phase"] = Phase.ToString(),
                    ["extraRoutes"] = ExtraOilRoutes,
                });
        }

        DesiredOilRoutes = routes;
    }

    /// <summary>Keeps the camp standard, adds production capacity and chooses the next upgrade.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="home">The anchor of the opening's headquarters.</param>
    private void BuildUp(DecisionContext context, Point home)
    {
        CampBuildingSet camp = _camp ?? throw new InvalidOperationException("The strategy was not prepared.");
        bool isCalm = !context.Manager<CampDefenseManager>().IsThreatened;
        _standard!.Update(context, home);
        _capacity.Update(context, camp, isCalm);
        _technology.Update(context, camp, _deliveries, isCalm, AttackTarget ?? RallyTarget,
            wantsAircraft: Phase == GamePhase.Pressure);
    }

    /// <summary>Ends the approval of a target whose sortie the combat manager reported as ended.</summary>
    private void EndSortie(DecisionContext context)
    {
        if (context.Manager<CombatManager>().LastSortieEnd is not { } end)
        {
            return;
        }

        if (end.Outcome == SortieOutcome.Unreachable)
        {
            _attack.MarkUnreachable(end.Target, context.CurrentTick);
        }
        else if (_approvedForecast is { } approved && approved.Tile == end.Target)
        {
            _calibration.Record(approved.OwnerId, approved.Forecast, end.Killed, end.Lost);
            _approvedForecast = null;
            Record(context.World, "SortieCalibrated", "the observed trade of the sortie corrects the forecast",
                values: new Dictionary<string, object?>
                {
                    ["owner"] = approved.OwnerId,
                    ["forecast"] = approved.Forecast,
                    ["observed"] = SortieForecast.ObservedLogTrade(end.Killed, end.Lost),
                    ["correction"] = _calibration.Correction(approved.OwnerId),
                    ["sorties"] = _calibration.Sorties(approved.OwnerId),
                });
        }

        if (end.Target == AttackTarget)
        {
            Record(context.World, "AttackEnded", "the combat manager reported the end of the sortie",
                values: new Dictionary<string, object?>
                {
                    ["target"] = end.Target,
                    ["outcome"] = end.Outcome.ToString(),
                });
            AttackTarget = null;
        }
    }

    /// <summary>Withdraws an approval whose squad did not depart in time or whose target is gone before it did.</summary>
    private void WithdrawStaleApproval(DecisionContext context, IReadOnlyList<AttackCandidate> candidates)
    {
        if (AttackTarget is not Point target || context.Manager<CombatManager>().SortieTarget == target)
        {
            return;
        }

        string? reason = context.CurrentTick - _approvalTick > DepartureTimeoutTicks
            ? "the squad did not depart in time"
            : context.Manager<CampDefenseManager>() is { IsRecalling: true } or { LacksDefenders: true }
                ? "the camp needs its units"
                : candidates.All(candidate => candidate.Tile != target)
                    ? "the target is no candidate any more"
                    : null;
        if (reason is null)
        {
            return;
        }

        Record(context.World, "WithdrawAttack", reason, values: new Dictionary<string, object?> { ["target"] = target });
        AttackTarget = null;
    }

    /// <summary>
    /// Approves the help for an allied camp under attack once the army matches the attackers, and otherwise an attack
    /// when <see cref="AttackDecision"/> expects the army to win.
    /// </summary>
    private void Approve(DecisionContext context, IReadOnlyList<AttackCandidate> candidates, AttackCandidate? ally)
    {
        int idleResources = ProductionBudget.Uncommitted(context.World);
        Point? alliedArmy = context.World.VictoryMode == MultiplayerVictoryMode.AllyWin
            ? AllySupport.FindAlliedArmy(context.World)
            : null;
        List<AttackCandidate> open = [.. candidates.Where(candidate =>
            !_attack.IsRouteDefended(candidate.Tile, context.CurrentTick))];
        AiMobileObservation[] army = Army(context);
        bool isArmyFull = context.Manager<CombatManager>().IsArmyFull;
        bool IsWorthwhile(AttackCandidate candidate) =>
            Forecast(context, army, candidate) is var outlook && outlook.Now >= outlook.Required &&
            (outlook.Later <= outlook.Now + WaitMargin || isArmyFull);
        bool CanPursue(AttackCandidate candidate) =>
            !IsCampLost && !context.Manager<CampDefenseManager>().IsThreatened &&
            _pursuit.Remaining(candidate.OwnerId, context.CurrentTick) > 0 &&
            _attack.TravelTiles(context, candidate.Tile) is int tiles &&
            _pursuit.CanReach(candidate.OwnerId, context.CurrentTick, tiles, army) &&
            Forecast(context, army, candidate) is var outlook && outlook.Now >= outlook.Required;
        (AttackCandidate Target, string Reason)? Choose() =>
            _attack.Choose(open, _armyPower, _armyUnits, idleResources, Superiority, alliedArmy, IsCampLost,
                IsWorthwhile, CanPursue);
        (AttackCandidate Target, string Reason)? choice =
            ally is not null && _armyUnits >= AttackDecision.MinimumUnits && _armyPower >= ally.Defense
                ? (ally, "allyDefense")
                : Choose();
        for (int checks = 1; choice is { } chosen && !IsRouteOpen(context, army, chosen.Target, chosen.Reason);
             checks++)
        {
            _attack.MarkRouteDefended(chosen.Target.Tile, context.CurrentTick);
            Record(context.World, "RouteDefended", "the towers along the route are too strong for the army",
                values: new Dictionary<string, object?> { ["target"] = chosen.Target.Tile });
            open.Remove(chosen.Target);
            choice = checks < MaximumRouteChecks ? Choose() : null;
        }

        if (choice is null)
        {
            return;
        }

        (AttackCandidate target, string reason) = choice.Value;
        SortieFeatures features = SortieFeatures.Measure(context.WorldModel, army, target.Tile);
        SortieOutlook forecast = Forecast(context, army, target);
        _approvedForecast = (target.Tile, target.OwnerId, forecast.Raw);
        AttackTarget = target.Tile;
        _approvalTick = context.CurrentTick;
        _hasAttacked = true;
        Record(context.World, "ApproveAttack", reason switch
            {
                "counterAttack" => "the enemy's army fell sharply and the army matches the defense",
                "pursuit" => "the camp repelled this opponent and the army can reach a profitable target",
                "allyDefense" => "an allied camp is attacked and the army matches the attackers",
                "allies" => "the place nearest to the allied army that the army beats",
                "forecast" => "the forecast trade of the sortie pays, and waiting a minute would not pay clearly more",
                "fullArmy" => "the army is full or resources stay unused, so it attacks the weakest target",
                "lastStand" => "the camp is lost, so the army attacks the weakest target of the nearest enemy",
                _ => "the army reaches the superiority over the defense of the target",
            },
            values: new Dictionary<string, object?>
            {
                ["target"] = target.Tile,
                ["reason"] = reason,
                ["responseTicks"] = reason == "pursuit"
                    ? AttackDecision.CounterAttackWindowTicks - _pursuit.Remaining(target.OwnerId, context.CurrentTick)
                    : null,
                ["value"] = target.Value,
                ["defense"] = target.Defense,
                ["armyPower"] = _armyPower,
                ["armyUnits"] = _armyUnits,
                ["superiority"] = Superiority,
                ["owner"] = target.OwnerId,
                ["enemyArmy"] = _attack.EnemyArmyOf(target.OwnerId),
                ["enemyArmyPeak"] = _attack.EnemyArmyPeakOf(target.OwnerId),
                ["enemyArmies"] = _attack.EnemyArmy,
                ["idleResources"] = idleResources,
                ["towerValue"] = features.TowerValue,
                ["towerRange"] = features.TowerRange,
                ["armyValue"] = features.ArmyValue,
                ["outrangingShare"] = features.OutrangingShare,
                ["forecast"] = forecast.Raw,
                ["forecastNow"] = forecast.Now,
                ["forecastLater"] = forecast.Later,
                ["forecastRequired"] = forecast.Required,
            });
    }

    /// <summary>The forecast of a sortie against a place, now and a minute later, and the trade it has to reach.</summary>
    /// <param name="Raw">The fitted model's logarithmic trade now, without the correction of the match.</param>
    /// <param name="Now">The corrected logarithmic trade now.</param>
    /// <param name="Later">The corrected logarithmic trade a minute later, with the projected strength and defense.</param>
    /// <param name="Required">The logarithmic trade the sortie has to reach now.</param>
    private readonly record struct SortieOutlook(double Raw, double Now, double Later, double Required);

    /// <summary>Forecasts a sortie against a place now and a minute later (<see cref="SortieForecast"/>).</summary>
    /// <remarks>
    /// The configuration's superiority shifts the required trade from <see cref="BalancedRequiredLogTrade"/> by the
    /// logarithm of its ratio to the balanced superiority. When the army falls behind the place's defense, it accepts
    /// <see cref="FallingBehindAllowance"/> less, because waiting would only cost more.
    /// </remarks>
    private SortieOutlook Forecast(DecisionContext context, IReadOnlyList<AiMobileObservation> army,
        AttackCandidate candidate)
    {
        SortieFeatures features = SortieFeatures.Measure(context.WorldModel, army, candidate.Tile);
        int enemyArmy = _attack.EnemyArmyOf(candidate.OwnerId);
        double correction = _calibration.Correction(candidate.OwnerId);
        double raw = SortieForecast.LogTrade(_armyPower, candidate.Defense, enemyArmy, _armyUnits, features);
        double later = SortieForecast.LogTrade(_timing.ProjectArmy(context.CurrentTick, _armyPower),
            _timing.ProjectDefense(context.CurrentTick, candidate), enemyArmy, _armyUnits, features) + correction;
        double now = raw + correction;
        double required = BalancedRequiredLogTrade + Math.Log(Superiority / BalancedSuperiority) -
            (later < now - FallingBehindMargin ? FallingBehindAllowance : 0);
        return new SortieOutlook(raw, now, later, required);
    }

    /// <summary>Checks that the army also beats a place together with the towers its route passes.</summary>
    /// <remarks>
    /// A route is planned for the chosen place only: the path searches of all places would cost too much in every
    /// decision. The help for an ally and a lost camp's last stand go anyway. A place chosen by the forecast has to
    /// reach the required trade also with the defense of the route as its defense.
    /// </remarks>
    private bool IsRouteOpen(DecisionContext context, IReadOnlyList<AiMobileObservation> army,
        AttackCandidate target, string reason)
    {
        if (reason is "allyDefense" or "lastStand")
        {
            return true;
        }

        IReadOnlyList<RememberedStructure> towers =
            context.Manager<CombatManager>().FindPassedTowers(context, target.Tile);
        if (towers.Count == 0)
        {
            return true;
        }

        int defense = AttackDecision.RateWithRoute(context, target.Tile, towers, _armyForce, _armyPower);
        double ratio = reason == "counterAttack" ? 1 : Superiority;
        return _armyPower >= ratio * defense && (reason is not ("forecast" or "pursuit") ||
            Forecast(context, army, target with { Defense = defense }) is var outlook &&
            outlook.Now >= outlook.Required);
    }

    /// <summary>Chooses the tile toward which the army gathers.</summary>
    /// <remarks>
    /// An approved target is the rally. Otherwise the rally stays while it is still a candidate, or, without
    /// candidates, while it is still a reachable enemy start that is not known to be empty.
    /// </remarks>
    private void UpdateRally(DecisionContext context, IReadOnlyList<AttackCandidate> candidates, Point home)
    {
        Point? rally = AttackTarget;
        if (rally is null && candidates.Count > 0)
        {
            rally = candidates.Any(candidate => candidate.Tile == RallyTarget)
                ? RallyTarget
                : AttackDecision.RallyCandidate(candidates).Tile;
        }
        else if (rally is null)
        {
            EnemyStartPosition[] starts = [.. context.WorldModel.EnemyStarts.Where(start =>
                start.Status != StartPositionStatus.Empty && _attack.IsAllowed(context, start.Tile))];
            rally = starts.Any(start => start.Tile == RallyTarget)
                ? RallyTarget
                : starts
                    .OrderBy(start => _attack.IsOnGround(context, start.Tile) ? 0 : 1)
                    .ThenBy(start => start.Status == StartPositionStatus.Occupied ? 0 : 1)
                    .ThenBy(start => Math.Max(Math.Abs(start.Tile.X - home.X), Math.Abs(start.Tile.Y - home.Y)))
                    .ThenBy(start => start.PlayerId)
                    .Select(start => (Point?)start.Tile)
                    .FirstOrDefault();
        }

        if (rally != RallyTarget)
        {
            Record(context.World, "Rally", rally is null ? "no enemy place is known to gather toward"
                    : AttackTarget is not null ? "the army gathers toward the approved target"
                    : candidates.Count > 0 ? "the army gathers toward the best attack candidate"
                    : "the army gathers toward an enemy start",
                values: new Dictionary<string, object?> { ["rally"] = rally, ["candidates"] = candidates.Count });
        }

        RallyTarget = rally;
    }

    /// <summary>Checks whether the player has lost every structure and has no mobile headquarters to rebuild with.</summary>
    /// <remarks>
    /// Every building comes from the headquarters, and a new one only from the vehicle factory
    /// (<see cref="HeadquartersRebuild"/>), so such a player can only fight with the units it has left.
    /// </remarks>
    private void UpdateCampLost(AiWorldView world)
    {
        bool isLost = !world.OwnStructureObservations.Any(structure =>
                structure.State is not (StructureState.Destroying or StructureState.Recycling)) &&
            !world.OwnUnitObservations.Any(unit => AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId));
        if (isLost != IsCampLost)
        {
            Record(world, "CampLost", isLost ? "no structure and no mobile headquarters is left"
                    : "a structure or a mobile headquarters exists again",
                values: new Dictionary<string, object?> { ["isLost"] = isLost });
        }

        IsCampLost = isLost;
    }

    /// <summary>Sets the phase from what is known of the enemies.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="opening">The opening manager, which tells whether the army forms before the hand-over.</param>
    private void UpdatePhase(DecisionContext context, OpeningManager opening)
    {
        bool hasEnemyLeft = context.World.Players.Any(player =>
            player.Relationship == AiPlayerRelationship.Enemy && !player.IsEliminated);
        bool isHidden = context.WorldModel.EnemyStructures.Count == 0 &&
            context.WorldModel.EnemyStarts.All(start => start.Status == StartPositionStatus.Empty);
        GamePhase phase = hasEnemyLeft && isHidden ? GamePhase.Endgame
            : _hasAttacked ? GamePhase.Pressure
            : GamePhase.BuildUp;
        if (phase != Phase)
        {
            Record(context.World, "Phase", phase switch
                {
                    GamePhase.Endgame => "an enemy is left, but nothing of it is known",
                    _ when Phase == GamePhase.Endgame => "an enemy structure or start is known again",
                    GamePhase.BuildUp when !opening.IsHandedOver =>
                        "the opening's first route delivers, and the configuration forms the army early",
                    GamePhase.BuildUp => "the opening has handed the camp over",
                    _ => "the army attacked",
                },
                values: new Dictionary<string, object?> { ["from"] = Phase.ToString(), ["to"] = phase.ToString() });
        }

        Phase = phase;
    }

    /// <summary>Gets the living units of the combat manager, ordered by identifier.</summary>
    private static AiMobileObservation[] Army(DecisionContext context)
    {
        IReadOnlySet<Guid> owned = context.Manager<CombatManager>().AssignedUnitIds;
        return [.. context.World.OwnUnitObservations.Where(unit => owned.Contains(unit.Id)).OrderBy(unit => unit.Id)];
    }

    /// <summary>Gets the own ground units whose reach may decide which places the army can attack, the army first.</summary>
    private static IEnumerable<AiMobileObservation> Pathfinders(DecisionContext context,
        IReadOnlyList<AiMobileObservation> army) =>
        army.Concat(context.World.OwnUnitObservations.OrderBy(unit => unit.Id))
            .Where(unit => !unit.IsAirborne && !unit.IsLeavingProducer && unit.ContainerEntityId is null);

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        entries.Add(State("Strategy", new Dictionary<string, object?>
        {
            ["desiredOilRoutes"] = DesiredOilRoutes,
            ["phase"] = Phase.ToString(),
            ["rally"] = RallyTarget,
            ["attackTarget"] = AttackTarget,
            ["superiority"] = Superiority,
            ["armyUnits"] = _armyUnits,
            ["armyPower"] = _armyPower,
            ["enemyArmy"] = _attack.EnemyArmy,
            ["enemyArmies"] = _attack.EnemyArmies
                .OrderBy(army => army.Key)
                .Select(army => (object?)new Dictionary<string, object?>
                {
                    ["owner"] = army.Key,
                    ["power"] = army.Value,
                })
                .ToArray(),
        }));
    }
}
