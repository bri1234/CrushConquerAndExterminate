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

using GameAi.AiBotArgon.BuildGoals;
using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Maintenance;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.AiBotArgon.Managers.Supply;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Oil;
using GameAi.BuildingPlacement.Opening;
using GameAi.TerrainAnalysis;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Opening;

/// <summary>Chooses the first camp site, deploys the starting vehicles, and builds the camp.</summary>
/// <param name="randomSeed">The seed choosing among similarly rated headquarters sites.</param>
/// <param name="maximumTankersPerRoute">
/// The most tankers the skill level allows on one route; at one the opening orders no tanker beside the power
/// station's own.
/// </param>
public sealed class OpeningManager(int randomSeed, int maximumTankersPerRoute = int.MaxValue) : GameManager,
    IProductionOrderClient
{
    /// <summary>The losses of a building after which the opening leaves it to the camp standard.</summary>
    private const int GiveUpLosses = 3;

    /// <summary>How long the opening lasts at most before it hands the camp over to the strategy: 20 min.</summary>
    /// <remarks>
    /// Every opening against a passive slot completed within 19 min in A10. Against Helium a camp whose buildings were
    /// destroyed faster than they were rebuilt never completed it, and the strategy never ran.
    /// </remarks>
    internal const int HandOverTicks = 20 * 60 * GameRules.TicksPerSecond;

    /// <summary>The ticks the mobile extractor waits at its source for own units to leave the extractor's site.</summary>
    private const int MaximumExtractorWaitTicks = 600;

    /// <summary>The distance from the extractor's anchor within which the mobile extractor waits for its site.</summary>
    private const int ExtractorWaitRadiusInTiles = 3;

    /// <summary>The margin around the headquarters' site within which a passing mobile extractor holds it up.</summary>
    private const int ExtractorPassMarginInTiles = 2;

    /// <summary>The ticks the headquarters waits at most for the mobile extractor to drive past its site.</summary>
    private const int MaximumExtractorPassTicks = 600;

    /// <summary>The own structures lost recently, shared with the camp standard.</summary>
    private readonly LostBuildings _losses = new();

    private CampBuildingSet? _buildings;
    private readonly HeadquartersDeployment _headquarters = new();

    /// <summary>
    /// The first extractor's deployment. When the site's source fails, the sources within the supply manager's route
    /// cost limit come first, then the nearest: on MLTI_11 the best ranked source lay across the map.
    /// </summary>
    private readonly OilExtractorDeployment _oilExtractor = new(SupplyManager.MaximumSourceRouteCost);

    /// <summary>Keeps the site of the first extractor free of own units.</summary>
    private readonly OpeningSiteClearance _extractorClearance = new();

    /// <summary>The tick from which the mobile extractor waits at its source for own units, or null.</summary>
    private int? _extractorWaitTick;

    /// <summary>The tick from which the headquarters waits for the mobile extractor to drive past, or null.</summary>
    private int? _extractorPassTick;

    /// <summary>Whether strategy has assigned the opening task.</summary>
    private bool _started;

    /// <summary>Gets whether strategy has assigned the opening task.</summary>
    public bool IsStarted => _started;

    /// <summary>The per-match construction goals and their observed progress.</summary>
    private BuildGoalRunner? _goals;

    /// <summary>The request most recently submitted to production, if any.</summary>
    private Guid? _submittedRequestId;

    /// <summary>The milestone after which the opening adds nothing more to the oil routes.</summary>
    private BuildGoalCondition? _economyMilestone;

    /// <summary>Gets the chosen site with its oil source, first extractor and power station, or null.</summary>
    public HeadquartersSite? Site { get; private set; }

    /// <summary>Gets the safety of every oil source relative to the chosen camp.</summary>
    public IReadOnlyDictionary<Guid, OilPatchSafety> OilSafety { get; private set; } =
        new Dictionary<Guid, OilPatchSafety>();

    /// <summary>Gets the terrain regions, or null when no headquarters could be planned.</summary>
    internal RegionMap? Regions { get; private set; }

    /// <summary>Gets whether deployment and the camp construction goals are complete.</summary>
    /// <remarks>Once true, this remains true for the rest of the match.</remarks>
    public bool IsCompleted { get; private set; }

    /// <summary>Gets whether the opening has handed the camp over to the strategy.</summary>
    /// <remarks>
    /// That happens when its goals are complete or after <see cref="HandOverTicks"/>, whichever comes first. The
    /// opening keeps working on its open goals afterwards, in their budget class. Once true, this remains true for the
    /// rest of the match.
    /// </remarks>
    public bool IsHandedOver { get; private set; }

    /// <summary>Gets whether the opening has built its oil route, including the tanker it orders.</summary>
    /// <remarks>
    /// From then on the opening adds nothing to the oil routes, so the supply manager maintains and expands them
    /// while the opening builds the rest of the camp. Once true, this remains true for the rest of the match.
    /// </remarks>
    public bool IsEconomyComplete { get; private set; }

    /// <summary>Gets whether the headquarters and first oil extractor need no further deployment action.</summary>
    /// <remarks>Once true, this remains true even if either building is later lost.</remarks>
    public bool IsDeploymentComplete { get; private set; }

    /// <summary>Gets the own structures lost recently, which the camp standard shares.</summary>
    internal LostBuildings LostBuildings => _losses;

    /// <summary>Gets units currently moving off the site of the headquarters or of the first extractor.</summary>
    internal IReadOnlyCollection<Guid> UnitsClearingSites =>
        [.. _headquarters.ClearedUnits, .. _extractorClearance.OrderedUnits];

    /// <summary>Assigns the opening task to this manager.</summary>
    public void Start() => _started = true;

    /// <inheritdoc/>
    protected override void OnPrepare(PreparationContext context)
    {
        PrepareSite(context.World);
        PrepareBuildGoals(context);
        if (context.CurrentTick > 0)
        {
            ResumeBuildGoals(context.World);
        }
    }

    /// <summary>Counts the unit goals of a resumed match as reached whose units the camp already holds.</summary>
    /// <remarks>
    /// The building goals read the world, so the opening of a resumed match goes on with its first missing building.
    /// The unit goals count only the units their own order produced, which a new instance cannot tell from the others.
    /// </remarks>
    /// <param name="world">The world view of the preparation.</param>
    private void ResumeBuildGoals(AiWorldView world)
    {
        int[] held = _goals!.GiveUpHeldUnitGoals(world);
        Record(world, "ResumeBuildGoals", "a resumed match; the unit goals whose units stand count as reached",
            values: new Dictionary<string, object?> { ["definitions"] = held });
    }

    /// <summary>Defines the camp goals and the milestones that unlock later work.</summary>
    /// <remarks>
    /// With one long-range tower instead of two when the army comes first
    /// (<see cref="StrategyManager.LongRangeTowers"/>).
    /// </remarks>
    /// <param name="context">The preparation context with the world and unit-owning managers.</param>
    private void PrepareBuildGoals(PreparationContext context)
    {
        var campDefenseManager = context.Manager<CampDefenseManager>();
        var maintenanceManager = context.Manager<MaintenanceManager>();
        var strategy = context.Manager<StrategyManager>();
        CampBuildingSet camp = CampBuildingSet.Resolve(context.World.Faction);

        var plan = new BuildGoalPlan();
        BuildGoal power = plan.Build(camp.PowerStationDefinitionId);

        // Products of one producer share its build rate, so the first income building gets the headquarters alone.
        BuildGoal vehicleFactory = plan.Build(camp.VehicleFactoryDefinitionId).After(power.Operational);

        BuildGoal vehicles = plan.OrderUnits(campDefenseManager, SelectDefenseVehicle(camp), 3).After(vehicleFactory.Operational);
        
        BuildGoal research = plan.Build(camp.ResearchBuildingDefinitionId).After(vehicles.Started);
        BuildGoal factoryUpgrade = plan.Upgrade(camp.VehicleFactoryDefinitionId, 2).After(research.Operational, power.Operational);
        BuildGoal economy = maximumTankersPerRoute > 1
            ? plan.ProduceNewUnits(camp.TankerDefinitionId, 1).After(factoryUpgrade.Completed)
            : factoryUpgrade;
        BuildGoal powerUpgrade = plan.Upgrade(camp.PowerStationDefinitionId, 2).After(economy.Completed);
        BuildGoal weapons = plan.Build(camp.WeaponsBuildingDefinitionId).After(powerUpgrade.Completed);
        BuildGoal weaponsUpgrade = plan.Upgrade(camp.WeaponsBuildingDefinitionId, 2).After(weapons.Started);
        
        BuildGoal firstTower = plan.Build(camp.LongRangeTowerDefinitionId).After(weaponsUpgrade.Completed);
        BuildGoal lastTower = strategy.LongRangeTowers > 1
            ? plan.Build(camp.LongRangeTowerDefinitionId, strategy.LongRangeTowers).After(firstTower.Operational)
            : firstTower;

        BuildGoal infantryFactory = plan.Build(camp.InfantryFactoryDefinitionId).After(lastTower.Operational);

        plan.OrderUnits(maintenanceManager, camp.TechnicianDefinitionId, 4).After(infantryFactory.Operational);

        _goals = new BuildGoalRunner(plan);
        _economyMilestone = economy.Completed;
        _submittedRequestId = null;
    }

    /// <summary>Chooses the vehicle the opening orders for the camp defense.</summary>
    /// <param name="camp">The faction's buildings and standard vehicles.</param>
    /// <returns>The most expensive armed standard vehicle that a new vehicle factory can build.</returns>
    /// <remarks>
    /// The factory upgrade waits until these vehicles are in production, so they must not need it.
    /// The light assault vehicle of the Remnants, the hover buggy, requires upgrade level one.
    /// </remarks>
    internal static int SelectDefenseVehicle(CampBuildingSet camp)
    {
        int[] standardVehicles =
        [
            camp.ScoutVehicleDefinitionId,
            camp.LightAssaultVehicleDefinitionId,
            camp.SpecialistVehicleDefinitionId,
            camp.TankVehicleDefinitionId,
            camp.HeavySupportVehicleDefinitionId,
            camp.HeavyAssaultVehicleDefinitionId,
            camp.UltimateVehicleDefinitionId,
        ];

        int selected = camp.LightAssaultVehicleDefinitionId;
        int selectedCost = -1;
        foreach (int definitionId in standardVehicles)
        {
            ProductionDefinition product = ProductionDefinitionCatalog.Get(definitionId);
            if (product.RequiredUpgradeLevel > 0 || product.Cost <= selectedCost ||
                !CombatLoadoutResolver.TryResolve(definitionId, 0, out CombatDefinition? combat) ||
                !combat.IsArmed || !combat.HasUsableRange)
            {
                continue;
            }

            selected = definitionId;
            selectedCost = product.Cost;
        }

        return selected;
    }

    /// <summary>Chooses the opening site and rates the oil sources before strategy prepares its economy scenario.</summary>
    /// <param name="world">The world view of the preparation.</param>
    private void PrepareSite(AiWorldView world)
    {
        CampBuildingSet buildings = _buildings = CampBuildingSet.Resolve(world.Faction);
        HeadquartersSiteOptions options = HeadquartersSiteOptions.Default;
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        IReadOnlyDictionary<int, Point> existing = ExistingCampBuildings.Find(
            world.OwnStructureObservations, buildings, options.ConnectivityRadiusInTiles);
        AiPathCostMap travelCosts;
        if (existing.TryGetValue(buildings.HeadquartersDefinitionId, out Point headquarters))
        {
            travelCosts = ExistingCampBuildings.FindTrafficReach(spatial, buildings.MobileHeadquartersDefinitionId,
                headquarters, skipEnclosedOrigins: true);
        }
        else if (world.OwnUnitObservations.FirstOrDefault(unit =>
                     AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId)) is { } vehicle)
        {
            travelCosts = spatial.FindPathCosts(buildings.MobileHeadquartersDefinitionId,
                AiGeometry.GetCell(vehicle.Position), int.MaxValue);
        }
        else
        {
            Site = null;
            OilSafety = new Dictionary<Guid, OilPatchSafety>();
            Regions = null;
            Record(world, "SelectSite", "no headquarters and no mobile headquarters");
            return;
        }

        PlacementMapSnapshot map = PlacementMapSnapshot.Create(world, ignoreFogOfWar: true);

        // A reach without any source is no reach: on MLTI_13 (start 2) the search from the extractor's first cell found
        // none, and the extractor deployed at the site's source 25 s later.
        AiPathCostMap? extractorReach = world.OwnUnitObservations.FirstOrDefault(unit =>
                AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId)) is { } extractor
            ? spatial.FindPathCosts(extractor.DefinitionId, AiGeometry.GetCell(extractor.Position), int.MaxValue)
            : null;
        if (extractorReach is { } reach &&
            map.OilPatches.All(patch => reach.GetCost(AiGeometry.GetTile(patch.Position)) is null))
        {
            extractorReach = null;
        }

        RegionMap regions = Regions = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
        IReadOnlyList<TerrainRegionEvaluation> evaluations = TerrainRegionEvaluator.Evaluate(regions);
        var selector = new HeadquartersSiteSelector(
            spatial,
            map.GetTerrain,
            regions,
            evaluations,
            map.OilPatches,
            buildings,
            travelCosts,
            options,
            randomSeed,
            existing,
            enemyUnits: world.VisibleEnemyUnitObservations,
            enemyStructures: world.VisibleEnemyStructureObservations,
            extractorReach: extractorReach);
        Site = selector.Select().Selected;
        bool isSupplyOnly = Site is null;
        Site ??= selector.SelectSupplyOnly();
        bool isStandingCamp = Site is null;
        Site ??= StandingCamp.Restore(buildings, existing, world.OwnStructureObservations, map.OilPatches, regions);
        OilSafety = Site is { } site
            ? selector.RateOilSources(site)
            : new Dictionary<Guid, OilPatchSafety>();
        RecordSite(world, existing.Count > 0, isSupplyOnly, isStandingCamp);
    }

    /// <summary>Explains the selected headquarters site to the diagnostics sink.</summary>
    /// <param name="world">The world view of the preparation.</param>
    /// <param name="hasExistingCamp">Whether the site was derived from buildings already standing.</param>
    /// <param name="isSupplyOnly">Whether no site passed the selection rules, so only the supply was chosen.</param>
    /// <param name="isStandingCamp">Whether no supply passed them either, so the standing camp was taken.</param>
    private void RecordSite(AiWorldView world, bool hasExistingCamp, bool isSupplyOnly, bool isStandingCamp)
    {
        if (Site is not { } site)
        {
            Record(world, "SelectSite", "no site passed the selection rules");
            return;
        }

        string reason = isStandingCamp ? "no site passed the selection rules; the standing camp is taken as it is"
            : isSupplyOnly ? "no site passed the selection rules; best supply without a camp layout"
            : hasExistingCamp ? "best site around the existing camp"
            : "best rated site";
        Record(world, "SelectSite", reason, site.OilPatchId, values: new Dictionary<string, object?>
            {
                ["headquarters"] = site.HeadquartersAnchor,
                ["oilExtractor"] = site.OilExtractorAnchor,
                ["powerStation"] = site.PowerStationAnchor,
                ["regionId"] = site.RegionId,
                ["travelDistance"] = site.TravelDistanceInTiles,
                ["tankerDistance"] = site.TankerDistanceInTiles,
                ["defenseScore"] = site.Rating.DefenseScore,
                ["travelScore"] = site.Rating.TravelScore,
                ["tankerScore"] = site.Rating.TankerScore,
                ["reserveScore"] = site.Rating.ReserveScore,
                ["total"] = site.Rating.Total,
                ["keepsEntrancesOpen"] = site.KeepsEntrancesOpen,
            });
    }

    /// <inheritdoc/>
    protected override void OnDecide(DecisionContext context)
    {
        if (!_started || IsCompleted)
        {
            return;
        }

        if (!IsHandedOver && context.CurrentTick >= HandOverTicks)
        {
            IsHandedOver = true;
            Record(context.World, "HandOver", "the opening has lasted 20 min; the strategy starts while it goes on");
        }

        if (!IsDeploymentComplete)
        {
            DecideDeployment(context);
        }
        else
        {
            DecideBuildGoals(context);
        }
    }

    /// <summary>Deploys the starting vehicles and tracks the units reserved for that work.</summary>
    /// <param name="context">The current decision.</param>
    private void DecideDeployment(DecisionContext context)
    {
        CampBuildingSet buildings = _buildings ??= CampBuildingSet.Resolve(context.World.Faction);
        OpeningInventory inventory = OpeningInventory.Take(context.World, buildings);
        IsDeploymentComplete = inventory.IsComplete;
        if (IsDeploymentComplete)
        {
            Record(context.World, "DeploymentComplete", "both starting vehicles deployed or can no longer deploy");
        }

        if (inventory.OilExtractor is null && inventory.MobileOilExtractor is { } extractor &&
            !WaitsForExtractorSite(context, buildings, inventory, extractor))
        {
            _oilExtractor.Update(context.World, context.Commands, buildings, extractor, Site, OilSafety);
        }

        if (inventory.Headquarters is null && inventory.MobileHeadquarters is { } headquarters)
        {
            _headquarters.Update(context.World, context.Commands, buildings, inventory,
                Site?.HeadquartersAnchor ?? AiGeometry.GetTile(headquarters.Position),
                mayDeploy: !WaitsForPassingExtractor(context.World, buildings, inventory, headquarters));
        }
    }

    /// <summary>Tells whether the headquarters waits for the mobile extractor to drive past its site.</summary>
    /// <remarks>
    /// The game's site check looks at the tile of a unit only, so the headquarters may deploy right next to the mobile
    /// extractor driving by, which then runs into a gap of the footprint and never gets out; on 7 of the converted
    /// runs against the passive slot the opening never completed for that. Helium waits the same way during its first
    /// 30 s, but on the converted maps the extractor passed the site after almost a minute. The wait is limited to
    /// <see cref="MaximumExtractorPassTicks"/>, so that an extractor that stops next to the site holds nothing up.
    /// </remarks>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="buildings">The faction's camp buildings.</param>
    /// <param name="inventory">The opening's buildings and vehicles.</param>
    /// <param name="headquarters">The mobile headquarters.</param>
    /// <returns>Whether the mobile extractor is within the margin around the site, and the wait has not run
    /// out.</returns>
    private bool WaitsForPassingExtractor(AiWorldView world, CampBuildingSet buildings, OpeningInventory inventory,
        AiMobileObservation headquarters)
    {
        Point anchor = _headquarters.Anchor ?? Site?.HeadquartersAnchor ?? AiGeometry.GetTile(headquarters.Position);
        Rectangle site = BuildingDefinitionCatalog.Get(buildings.HeadquartersDefinitionId).Footprint
            .GetTileBounds(anchor.X, anchor.Y);
        site.Inflate(ExtractorPassMarginInTiles, ExtractorPassMarginInTiles);
        if (inventory.MobileOilExtractor is not { } extractor || !site.Contains(AiGeometry.GetTile(extractor.Position)))
        {
            return false;
        }

        int since = _extractorPassTick ??= world.CurrentTick;
        return world.CurrentTick - since < MaximumExtractorPassTicks;
    }

    /// <summary>Sends own units off the site of the extractor's source and tells whether the extractor waits for them.</summary>
    /// <remarks>
    /// The game drops a deployment order at once when a unit stands on the site, or after the vehicle has been blocked
    /// for a second, and the deployment gives a source up after three lost orders. On MLTI_11 a camp defender walking
    /// to its post crossed the site, the source was given up within 40 ticks, and the extractor deployed across the
    /// map. Near its source, the extractor therefore waits without a new order, at most
    /// <see cref="MaximumExtractorWaitTicks"/>, while own units leave the site.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="buildings">The faction's camp buildings.</param>
    /// <param name="inventory">The opening's buildings and vehicles.</param>
    /// <param name="extractor">The mobile oil extractor.</param>
    /// <returns>Whether the extractor stands near its source and waits for own units to leave the site.</returns>
    private bool WaitsForExtractorSite(DecisionContext context, CampBuildingSet buildings, OpeningInventory inventory,
        AiMobileObservation extractor)
    {
        Guid? source = _oilExtractor.Source ?? Site?.OilPatchId;
        AiOilPatchObservation? patch = PlacementMapSnapshot.Create(context.World, ignoreFogOfWar: true).OilPatches
            .FirstOrDefault(patch => patch.Id == source);
        if (patch is null)
        {
            _extractorWaitTick = null;
            return false;
        }

        Point anchor = AiGeometry.GetTile(patch.Position);
        Rectangle site = BuildingDefinitionCatalog.Get(buildings.OilExtractorDefinitionId).Footprint
            .GetTileBounds(anchor.X, anchor.Y);
        bool isBlocked = _extractorClearance.Clear(context.World, context.Commands, site, extractor.Id, inventory);
        bool isNear = BuildingSiteChecker.GetChebyshevDistance(AiGeometry.GetTile(extractor.Position), anchor) <=
            ExtractorWaitRadiusInTiles;
        if (!isBlocked || !isNear)
        {
            _extractorWaitTick = null;
            return false;
        }

        int waitTick = _extractorWaitTick ??= context.CurrentTick;
        if (waitTick == context.CurrentTick)
        {
            Record(context.World, "WaitForExtractorSite", "own units stand on the site of the extractor's source",
                patch.Id);
        }

        return context.CurrentTick - waitTick < MaximumExtractorWaitTicks;
    }

    /// <summary>Updates the construction goals and sends their next request to production.</summary>
    /// <param name="context">The current decision.</param>
    /// <remarks>
    /// A lost building is requested again only after the wait of <see cref="BuildGoals.LostBuildings"/>. A building
    /// that the camp standard keeps and that was lost <see cref="GiveUpLosses"/> times in its memory is given up, so
    /// that a besieged tower site does not hold the opening back for the rest of the match; the camp standard
    /// rebuilds it later.
    /// </remarks>
    private void DecideBuildGoals(DecisionContext context)
    {
        BuildGoalRunner goals = _goals ?? throw new InvalidOperationException("Opening goals were not prepared.");
        ProductionManager production = context.Manager<ProductionManager>();
        _losses.Update(context);
        GiveUpBesiegedBuildings(context, goals);
        ProductionRequest? request = goals.Decide(context.World);

        // Only postpone optional research. The first factory upgrade unlocks the opening tanker.
        if (request is { Kind: ProductionRequestKind.Upgrade } && IsEconomyComplete &&
            context.Manager<CampDefenseManager>().ResponseCost is > 0 and var price &&
            ProductionBudget.Uncommitted(context.World) < price + ProductionBudget.UpgradePrice(context.World))
        {
            request = null;
        }

        if (request is { Kind: ProductionRequestKind.Build } &&
            _losses.IsWaiting(request.DefinitionId, context.CurrentTick))
        {
            request = null;
        }

        if (_submittedRequestId is Guid previousId && previousId != request?.Id)
        {
            production.Cancel(previousId);
        }

        if (request is not null)
        {
            if (request.Id != _submittedRequestId)
            {
                Record(context.World, "RequestBuildGoal", "next unfinished goal of the camp sequence", request.Id,
                    values: new Dictionary<string, object?>
                    {
                        ["kind"] = request.Kind.ToString(),
                        ["definitionId"] = request.DefinitionId,
                        ["quantity"] = request.Quantity,
                    });
            }

            production.Submit(request, this);
        }

        _submittedRequestId = request?.Id;
        if (!IsEconomyComplete && _economyMilestone?.IsMet(context.World) == true)
        {
            IsEconomyComplete = true;
            Record(context.World, "EconomyComplete", "the opening's tanker is produced; supply takes over the routes");
        }

        IsCompleted = goals.IsComplete(context.World);
        if (IsCompleted)
        {
            IsHandedOver = true;
            Record(context.World, "OpeningComplete", "every goal of the camp sequence is complete");
        }
    }

    /// <summary>Gives up the goals of buildings the camp standard keeps and that were lost too often.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="goals">The opening's goals.</param>
    private void GiveUpBesiegedBuildings(DecisionContext context, BuildGoalRunner goals)
    {
        CampBuildingSet camp = _buildings ??= CampBuildingSet.Resolve(context.World.Faction);
        foreach (int definitionId in CampStandard.KeptBuildings(camp))
        {
            if (_losses.Count(definitionId) >= GiveUpLosses && goals.GiveUpBuilding(definitionId, context.World))
            {
                Record(context.World, "GiveUpBuildGoal",
                    "the building was lost too often; the camp standard rebuilds it later",
                    values: new Dictionary<string, object?>
                    {
                        ["definitionId"] = definitionId,
                        ["losses"] = _losses.Count(definitionId),
                    });
            }
        }
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        entries.Add(State("Opening", new Dictionary<string, object?>
        {
            ["started"] = _started,
            ["deploymentComplete"] = IsDeploymentComplete,
            ["economyComplete"] = IsEconomyComplete,
            ["completed"] = IsCompleted,
            ["handedOver"] = IsHandedOver,
            ["headquarters"] = Site?.HeadquartersAnchor,
            ["oilExtractor"] = Site?.OilExtractorAnchor,
            ["powerStation"] = Site?.PowerStationAnchor,
            ["regionId"] = Site?.RegionId,
            ["submittedRequestId"] = _submittedRequestId,
        }));
    }

    /// <inheritdoc/>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result) =>
        _goals?.ReportCommandResult(requestId, result);
}
