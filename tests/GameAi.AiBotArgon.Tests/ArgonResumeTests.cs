/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Maintenance;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies what a new Argon takes over when a saved match is continued (B3).</summary>
public sealed class ArgonResumeTests
{
    /// <summary>The tick after which the test matches are saved and continued.</summary>
    private const int ResumeTick = 200;

    /// <summary>
    /// The camp defense takes the combat units within the camp, the army those in the field, and the match goes on
    /// without failures.
    /// </summary>
    /// <remarks>
    /// The tank in the field drives home before the resume, but stays far beyond the camp radius. The claims are checked
    /// before the first decision of the resumed match, because an army without a rally hands its units to the camp.
    /// </remarks>
    [Fact]
    public void ResumedArgonClaimsTheCampAndTheField()
    {
        HeadlessMatch match = Create(extraDefenders: 4, fieldTanks: [new Point(90, 20)], resumeTicks: [ResumeTick]);
        ArgonPlayerAi before = Player(match);
        while (match.CurrentTick < ResumeTick)
        {
            match.AdvanceTick();
        }

        ArgonPlayerAi resumed = Player(match);
        CampDefenseManager defense = resumed.Commander.Managers.OfType<CampDefenseManager>().Single();
        CombatManager combat = resumed.Commander.Managers.OfType<CombatManager>().Single();
        MobileEntity[] units = [.. match.State.Map.Entities.OfType<MobileEntity>()
            .Where(unit => unit.OwnerId == ArgonPlayerId &&
                CombatLoadoutResolver.TryResolve(unit.DefinitionId, 0, out CombatDefinition? weapon) && weapon.IsArmed)];
        MobileEntity field = Assert.Single(units, unit => unit.Id == FixtureId(0x05, 0));

        Assert.NotSame(before, resumed);
        Assert.Equal(units.Where(unit => unit != field).Select(unit => unit.Id).Order(), defense.AssignedUnitIds.Order());
        Assert.Equal([field.Id], combat.AssignedUnitIds);
        AdvanceDecision(match);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The maintenance of a resumed match takes the technicians that stand.</summary>
    [Fact]
    public void ResumedArgonKeepsItsTechnicians()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase, resumeTicks: [ResumeTick]);
        AddTechnician(match);
        while (match.CurrentTick < ResumeTick)
        {
            match.AdvanceTick();
        }

        MaintenanceManager maintenance = Player(match).Commander.Managers.OfType<MaintenanceManager>().Single();
        Assert.Single(maintenance.AssignedUnitIds);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// The opening of a resumed match does not order the camp's first vehicles again once the research building that
    /// waits for them stands, however many of them are left.
    /// </summary>
    /// <remarks>
    /// The first Argon orders the vehicles before the resume, and the order is still running after it, so none of them
    /// stands yet. Without the hand-over the new opening ordered them again in its first decision.
    /// </remarks>
    [Fact]
    public void ResumedOpeningDoesNotOrderItsVehiclesAgain()
    {
        var collector = new DecisionCollector();
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase, observer: collector,
            resumeTicks: [ResumeTick]);
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        HeadquartersSite site = Opening(match).Site!;
        AddBuilding(match, camp.OilExtractorDefinitionId, site.OilExtractorAnchor);
        int[] buildings =
            [camp.PowerStationDefinitionId, camp.VehicleFactoryDefinitionId, camp.ResearchBuildingDefinitionId];
        foreach (int definitionId in buildings)
        {
            AddBuilding(match, definitionId,
                site.Layout.First(building => building.BuildingDefinitionId == definitionId).Anchor);
        }

        while (match.CurrentTick < ResumeTick)
        {
            match.AdvanceTick();
        }

        for (int decision = 0; decision < 5; decision++)
        {
            AdvanceDecision(match);
        }

        int vehicle = OpeningManager.SelectDefenseVehicle(camp);
        AiDecisionRecord resumed = Assert.Single(collector.Of(nameof(OpeningManager), "ResumeBuildGoals"));
        Assert.Contains(vehicle, (int[])resumed.Values["definitions"]!);
        Assert.DoesNotContain(collector.Of(nameof(OpeningManager), "RequestBuildGoal"), record =>
            record.Tick >= ResumeTick && (int)record.Values["definitionId"]! == vehicle);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Adds an operational Argon building with its anchor on a tile.</summary>
    /// <param name="match">The match before the resume.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="tile">The anchor tile.</param>
    private static void AddBuilding(HeadlessMatch match, int definitionId, Point tile)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        match.State.Map.AddEntity(StructureFactory.Create(definition,
            definition.Footprint.GetAnchorPosition(tile.X, tile.Y), ArgonPlayerId));
    }

    /// <summary>Adds an Argon technician next to the camp.</summary>
    /// <param name="match">The match before the resume.</param>
    private static void AddTechnician(HeadlessMatch match)
    {
        int definitionId = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).TechnicianDefinitionId;
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var technician = new Infantry(AiGeometry.GetPosition(new Point(24, 24)), definition.MaximumHitPoints,
            ArgonPlayerId, definitionId, definition.SpriteId);
        technician.RestorePersistentState(FixtureId(0x07, 0));
        match.State.Map.AddEntity(technician);
    }
}
