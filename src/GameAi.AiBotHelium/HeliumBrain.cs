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

using GameAi.AiBotHelium.Economy;
using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Military;
using GameAi.AiBotHelium.Orders;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Opening;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium;

/// <summary>Coordinates Helium's economic and military decisions.</summary>
/// <remarks>Each player maintains its own observations, pending orders and command budget.</remarks>
/// <param name="randomSeed">The seed choosing among similarly rated headquarters sites and breaking ties in the region searches.</param>
internal sealed class HeliumBrain(int randomSeed)
{
    /// <summary>The margin around the headquarters site that the departing mobile extractor must have left.</summary>
    private const int ExtractorClearanceInTiles = 2;

    /// <summary>The match time after which the headquarters deploys even with the mobile extractor close by.</summary>
    private const int ExtractorWaitTicks = 30 * GameRules.TicksPerSecond;

    private readonly DamageMemory _damage = new();
    private readonly HomeDefense _home = new();
    private readonly OilSupply _oil = new();
    private readonly UnitChoice _units = new();
    private readonly MilitaryCommander _military = new(randomSeed);
    private readonly HeadquartersDeployment _headquarters = new();

    /// <summary>The order processor of the match, or null before preparation.</summary>
    private OrderProcessor? _processor;

    /// <summary>Gets the role definitions of Helium's faction, or null before preparation.</summary>
    public HeliumRoles? Roles
    {
        get;
        private set;
    }

    /// <summary>Gets the region graph of the map, or null before preparation.</summary>
    public RegionGraph? Regions
    {
        get;
        private set;
    }

    /// <summary>Gets the planned camp, or null before preparation.</summary>
    public CampPlan? Plan
    {
        get;
        private set;
    }

    /// <summary>Gets the hit points and positions remembered from the previous decision.</summary>
    public DamageMemory Damage => _damage;

    /// <summary>Gets the defense points and the threat at home of the latest decision.</summary>
    public HomeDefense Home => _home;

    /// <summary>Gets the oil chain of the latest decision.</summary>
    public OilSupply Oil => _oil;

    /// <summary>Gets the squads and their leadership.</summary>
    public MilitaryCommander Military => _military;

    /// <summary>Gets the facts of the latest decision, or null before the first one.</summary>
    public Situation? Situation
    {
        get;
        private set;
    }

    /// <summary>Gets the orders of the latest decision, or null before the first one.</summary>
    public OrderList? Orders
    {
        get;
        private set;
    }

    /// <summary>Resolves the faction roles, builds the region graph and plans the camp.</summary>
    /// <param name="world">The world view at match start.</param>
    public void Prepare(AiWorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);

        HeliumRoles roles = Roles = HeliumRoles.Resolve(world.Faction);
        _home.RememberHeadquarters(world, roles);
        AiMapView map = world.CreateMapSnapshot(ignoreFogOfWar: true).MapView;
        RegionMap regionMap = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
        Regions = RegionGraph.Create(regionMap, map.GetTerrain);
        CampPlan plan = Plan = CampPlan.Create(world, roles.Camp, regionMap, randomSeed);
        _processor = new OrderProcessor(new BuildSiteFinder(roles, plan, regionMap));
    }

    /// <summary>Runs one decision.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <remarks>Without a successful preparation Helium does nothing.</remarks>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commands);
        if (Roles is null || Regions is null || Plan is null || _processor is null)
        {
            return;
        }

        AiAlliances.AnswerOffers(world, commands);
        AiMapSnapshot snapshot = world.CreateMapSnapshot(ignoreFogOfWar: true);
        DormantUnitActivation.Run(world, commands, snapshot);
        _damage.Update(snapshot, world.CurrentTick);
        Situation situation = Situation = new Situation(world, snapshot, Roles, Regions);
        _home.Update(world, situation, _damage, Roles, Regions);
        _oil.Update(world, situation, _damage, Roles, Plan);
        _units.CountNewUnits(situation);

        DeployHeadquarters(world, commands);
        _oil.DeployExtractors(world, commands, Roles, Plan);
        RepairDispatcher.Dispatch(commands, situation, Roles, _damage, _oil);
        _military.Think(commands, situation, Roles, Regions, _home, _damage,
            _home.IsBuildingHit || _oil.IsExtractorThreatened,
            hasRepairTarget: RepairDispatcher.FindTarget(situation, Roles, _damage, _oil) is not null);
        bool isHomeThreatened = _military.Roster.IsHomeThreatened;

        var orders = Orders = new OrderList();
        BuildingRules.AddOrders(orders, world, situation, Roles, _oil, _home);
        _oil.AddOrders(orders, situation, Roles, isHomeThreatened);
        UpgradeRules.AddOrders(orders, world, situation, Roles);
        ProductionFacts facts = ProductionFacts.Collect(world, situation, Roles, _home, _oil.IncomeValue, isHomeThreatened);
        _units.AddOrders(orders, Roles, facts);
        TransporterRule.AddOrder(orders, Roles, facts);
        _processor.Process(orders, world, commands, _oil.IncomeValue, _home);

        _oil.ServeExtractors(commands);
    }

    /// <summary>Deploys the mobile headquarters at the planned site if the player has no headquarters.</summary>
    /// <remarks>
    /// The site check of <see cref="HeadquartersDeployment"/> looks at the tile of a unit only, so a
    /// headquarters may deploy right next to the mobile extractor that is just driving off, which
    /// then cannot get away. The headquarters therefore waits during the first 30 seconds until the
    /// mobile extractor has left the site and a margin of two tiles around it.
    /// </remarks>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    private void DeployHeadquarters(AiWorldView world, AiCommandIssuer commands)
    {
        CampBuildingSet camp = Roles!.Camp;
        OpeningInventory inventory = OpeningInventory.Take(world, camp);
        if (inventory.Headquarters is not null || inventory.MobileHeadquarters is not { } vehicle)
        {
            return;
        }

        Point origin = Plan!.Site?.HeadquartersAnchor ?? AiGeometry.GetTile(vehicle.Position);
        Point anchor = _headquarters.Anchor ?? origin;
        Rectangle site = BuildingDefinitionCatalog.Get(camp.HeadquartersDefinitionId).Footprint.GetTileBounds(anchor.X, anchor.Y);
        site.Inflate(ExtractorClearanceInTiles, ExtractorClearanceInTiles);
        if (world.CurrentTick < ExtractorWaitTicks && inventory.MobileOilExtractor is { } extractor &&
            site.Contains(AiGeometry.GetTile(extractor.Position)))
        {
            return;
        }

        _headquarters.Update(world, commands, camp, inventory, origin);
    }
}
