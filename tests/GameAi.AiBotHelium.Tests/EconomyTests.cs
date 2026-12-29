/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Economy;
using GameAi.AiBotHelium.Knowledge;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the acceptance of milestone M2: Helium builds its economy against a passive opponent.</summary>
public sealed class EconomyTests
{
    /// <summary>The match time within which the economy must stand.</summary>
    private const int MaximumTicks = 25 * 60 * GameRules.TicksPerSecond;

    /// <summary>
    /// Builds the headquarters, two extractors with power stations and tankers, both factories and the
    /// research building, and upgrades at least one building, on three different maps.
    /// </summary>
    /// <param name="faction">Helium's faction.</param>
    /// <param name="map">The terrain of the map.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, HeliumTestMap.Open)]
    [InlineData(GameSpriteFaction.Ashborn, HeliumTestMap.Cliff)]
    [InlineData(GameSpriteFaction.Mechanoids, HeliumTestMap.Divided)]
    public void HeliumBuildsItsEconomy(GameSpriteFaction faction, HeliumTestMap map)
    {
        HeadlessMatch match = HeliumTestMatch.Create(heliumFaction: faction, map: map);
        CampBuildingSet camp = HeliumRoles.Resolve(faction).Camp;

        while (!HasEconomy(match, camp) && match.CurrentTick < MaximumTicks)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.True(HasEconomy(match, camp), $"The economy is incomplete after {match.CurrentTick / GameRules.TicksPerSecond} s.");
        HeliumTestMatch.AdvanceDecision(match);
        OilSupply oil = HeliumTestMatch.Player(match).Brain.Oil;
        Assert.All(oil.Records, record => Assert.NotNull(record.PowerStationId));
        Assert.True(oil.IncomeValue >= 2);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets whether Helium's economy is complete.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="camp">Helium's camp buildings.</param>
    /// <returns>Whether every building and unit of the acceptance stands.</returns>
    private static bool HasEconomy(HeadlessMatch match, CampBuildingSet camp)
    {
        Building[] buildings = match.State.Map.Entities.OfType<Building>()
            .Where(building => building.OwnerId == HeliumTestMatch.HeliumPlayerId && building.State == StructureState.Operational)
            .ToArray();
        int tankers = match.State.Map.Entities.OfType<Vehicle>()
            .Count(vehicle => vehicle.OwnerId == HeliumTestMatch.HeliumPlayerId && vehicle.IsTanker);

        return Count(buildings, camp.HeadquartersDefinitionId) >= 1 &&
            Count(buildings, camp.OilExtractorDefinitionId) >= 2 &&
            Count(buildings, camp.PowerStationDefinitionId) >= 2 &&
            tankers >= 2 &&
            Count(buildings, camp.VehicleFactoryDefinitionId) >= 1 &&
            Count(buildings, camp.InfantryFactoryDefinitionId) >= 1 &&
            Count(buildings, camp.ResearchBuildingDefinitionId) >= 1 &&
            buildings.Any(building => building.UpgradeLevel > 0);
    }

    /// <summary>Counts the buildings of one definition.</summary>
    /// <param name="buildings">The operational buildings.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The number of buildings.</returns>
    private static int Count(Building[] buildings, int definitionId) =>
        buildings.Count(building => building.DefinitionId == definitionId);
}
