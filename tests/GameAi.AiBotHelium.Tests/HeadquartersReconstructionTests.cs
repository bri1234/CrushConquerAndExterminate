/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Orders;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the headquarters recovery rule through complete Helium decisions.</summary>
public sealed class HeadquartersReconstructionTests
{
    /// <summary>Rebuilds a lost headquarters at its retained anchor or the nearest free site and resumes base production.</summary>
    /// <param name="faction">The rebuilding faction.</param>
    /// <param name="blocked">Whether an enemy building occupies the previous headquarters site.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, false)]
    [InlineData(GameSpriteFaction.Ashborn, false)]
    [InlineData(GameSpriteFaction.Mechanoids, false)]
    [InlineData(GameSpriteFaction.Remnants, true)]
    [InlineData(GameSpriteFaction.Ashborn, true)]
    [InlineData(GameSpriteFaction.Mechanoids, true)]
    public void LostHeadquartersIsReconstructedAndProductionResumes(GameSpriteFaction faction, bool blocked)
    {
        HeadlessMatch match = HeliumTestMatch.Create(heliumFaction: faction,
            startingForce: HeadlessStartingForce.DeployedBase);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        int headquartersId = brain.Roles!.Camp.HeadquartersDefinitionId;
        StructureEntity original = match.State.Map.Entities.OfType<StructureEntity>()
            .Single(structure => structure.OwnerId == 1 && structure.DefinitionId == headquartersId);
        Point originalAnchor = AiGeometry.GetTile(original.Position);
        Assert.Equal(originalAnchor, brain.Home.LastHeadquartersAnchor);
        RemoveOwnStructures(match);
        foreach (MobileEntity unit in match.State.Map.Entities.OfType<MobileEntity>()
            .Where(unit => unit.OwnerId == 1).ToArray())
        {
            match.State.Map.RemoveEntity(unit);
        }

        AddPassiveIncome(match, faction, 4);
        if (blocked)
        {
            match.State.Map.AddEntity(StructureFactory.Create(BuildingDefinitionCatalog.Get(75), original.Position, 2));
        }

        for (int decision = 0; decision < 20 && FindHeadquarters(match, headquartersId) is null; decision++)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        StructureEntity rebuilt = Assert.IsAssignableFrom<StructureEntity>(FindHeadquarters(match, headquartersId));
        Assert.Equal(StructureState.Constructing, rebuilt.State);
        Point rebuiltAnchor = AiGeometry.GetTile(rebuilt.Position);
        if (blocked)
        {
            Assert.NotEqual(originalAnchor, rebuiltAnchor);
            Assert.InRange(Math.Abs(rebuiltAnchor.X - originalAnchor.X), 0, BuildSiteFinder.SearchRadiusInTiles);
            Assert.InRange(Math.Abs(rebuiltAnchor.Y - originalAnchor.Y), 0, BuildSiteFinder.SearchRadiusInTiles);
        }
        else
        {
            Assert.Equal(originalAnchor, rebuiltAnchor);
        }

        Assert.Contains(new HeliumOrder(80, HeliumOrderKind.Building, headquartersId), brain.Orders!.Orders);
        for (int decision = 0; decision < 180 && rebuilt.State != StructureState.Operational; decision++)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.Equal(StructureState.Operational, rebuilt.State);
        HeliumTestMatch.AdvanceDecision(match);
        Assert.Equal(rebuiltAnchor, brain.Home.LastHeadquartersAnchor);
        Assert.Single(match.State.Map.Entities.OfType<StructureEntity>(),
            structure => structure.OwnerId == 1 && structure.DefinitionId == headquartersId);
        Assert.Contains(match.State.Production.Orders, order => order.PlayerId == 1 &&
            order.DefinitionId == brain.Roles.Camp.InfantryFactoryDefinitionId);
    }

    /// <summary>Keeps the income threshold instead of rebuilding solely because resources exist.</summary>
    /// <param name="passiveBuildings">The number of surviving passive income buildings.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void HeadquartersRecoveryRequiresIncomeValueTwo(int passiveBuildings)
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        Point? originalAnchor = brain.Home.LastHeadquartersAnchor;
        RemoveOwnStructures(match);
        AddPassiveIncome(match, GameSpriteFaction.Remnants, passiveBuildings);
        for (int decision = 0; decision < 20; decision++)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.Equal(originalAnchor, brain.Home.LastHeadquartersAnchor);
        Assert.True(brain.Oil.IncomeValue < 2);
        Assert.DoesNotContain(brain.Orders!.Orders, order => order.DefinitionId == 72);
        Assert.Null(FindHeadquarters(match, 72));
    }

    /// <summary>Waits rather than placing a headquarters outside the search window when it is blocked.</summary>
    [Fact]
    public void BlockedRecoveryWindowDoesNotStartConstruction()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        Point center = Assert.IsType<Point>(brain.Home.LastHeadquartersAnchor);
        RemoveOwnStructures(match);
        AddPassiveIncome(match, GameSpriteFaction.Remnants, 4);
        for (int row = center.Y - 12; row <= center.Y + 12; row++)
        {
            for (int column = center.X - 12; column <= center.X + 12; column++)
            {
                match.State.Map.Tiles[column, row].Terrain = TerrainAttribute.DeepWater;
            }
        }

        for (int decision = 0; decision < 20; decision++)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Assert.Contains(new HeliumOrder(80, HeliumOrderKind.Building, 72), brain.Orders!.Orders);
        Assert.Null(FindHeadquarters(match, 72));
        Assert.DoesNotContain(match.State.Production.Orders, order => order.DefinitionId == 72);
    }

    /// <summary>Removes the initial buildings while retaining the headquarters anchor captured during preparation.</summary>
    /// <param name="match">The match whose first player loses its initial base.</param>
    private static void RemoveOwnStructures(HeadlessMatch match)
    {
        foreach (StructureEntity structure in match.State.Map.Entities.OfType<StructureEntity>()
            .Where(structure => structure.OwnerId == 1).ToArray())
        {
            match.State.Map.RemoveEntity(structure);
        }
    }

    /// <summary>Adds distant completed income buildings so recovery needs neither a producer nor construction range.</summary>
    /// <param name="match">The match receiving the surviving buildings.</param>
    /// <param name="faction">The rebuilding faction.</param>
    /// <param name="count">The number of passive buildings.</param>
    private static void AddPassiveIncome(HeadlessMatch match, GameSpriteFaction faction, int count)
    {
        int definitionId = HeliumRoles.Resolve(faction).SimplePassiveIncomeDefinitionId ??
            throw new InvalidOperationException("The test faction needs a passive income building.");
        for (int index = 0; index < count; index++)
        {
            BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
            StructureEntity structure = StructureFactory.Create(definition,
                definition.Footprint.GetAnchorPosition(5, 50 + index * 10), 1);
            structure.RestorePersistentState(new Guid(index + 1, 0, 0, "HQINCOME"u8.ToArray()));
            match.State.Map.AddEntity(structure);
        }
    }

    /// <summary>Gets the reconstructed headquarters of the first player, or null before construction starts.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="definitionId">The headquarters definition.</param>
    /// <returns>The headquarters site or operational headquarters.</returns>
    private static StructureEntity? FindHeadquarters(HeadlessMatch match, int definitionId) =>
        match.State.Map.Entities.OfType<StructureEntity>()
            .SingleOrDefault(structure => structure.OwnerId == 1 && structure.DefinitionId == definitionId);
}
