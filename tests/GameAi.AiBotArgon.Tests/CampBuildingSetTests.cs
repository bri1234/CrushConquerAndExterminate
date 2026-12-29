/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.Common;
using GameCoreLib.Buildings;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies that each faction's standard vehicles map to the shared sidebar roles.</summary>
public sealed class CampBuildingSetTests
{
    /// <summary>All seven standard vehicle roles resolve to distinct vehicles in sidebar order.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void StandardVehiclesResolveForEveryFaction(GameSpriteFaction faction)
    {
        CampBuildingSet camp = CampBuildingSet.Resolve(faction);
        int[] ids =
        [
            camp.ScoutVehicleDefinitionId,
            camp.LightAssaultVehicleDefinitionId,
            camp.SpecialistVehicleDefinitionId,
            camp.TankVehicleDefinitionId,
            camp.HeavySupportVehicleDefinitionId,
            camp.HeavyAssaultVehicleDefinitionId,
            camp.UltimateVehicleDefinitionId,
        ];

        Assert.Equal(7, ids.Distinct().Count());
        for (int index = 0; index < ids.Length; index++)
        {
            ProductionDefinition definition = ProductionDefinitionCatalog.Get(ids[index]);
            Assert.Equal(faction, definition.Faction);
            Assert.Equal(ProductionProductKind.Vehicle, definition.Kind);
            Assert.Equal(19 + index, definition.SidebarIconIndex);
        }
    }

    /// <summary>The repair bay role resolves to the faction's repair bay, which the headquarters builds.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void RepairBayResolvesForEveryFaction(GameSpriteFaction faction)
    {
        CampBuildingSet camp = CampBuildingSet.Resolve(faction);
        ProductionDefinition definition = ProductionDefinitionCatalog.Get(camp.RepairBayDefinitionId);

        Assert.True(BuildingDefinitionCatalog.Get(camp.RepairBayDefinitionId).IsRepairBay);
        Assert.Equal(faction, definition.Faction);
        Assert.Equal(camp.HeadquartersDefinitionId, definition.ProducerDefinitionId);
    }
}
