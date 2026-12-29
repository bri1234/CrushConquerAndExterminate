/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the technicians of milestone M6: a damaged extractor gets repaired.</summary>
public sealed class RepairTests
{
    /// <summary>
    /// The match time within which Helium owns a technician and an extractor; technicians follow an
    /// income value of 2, which the economy reaches after about 12 minutes.
    /// </summary>
    private const int PreparationTicks = 20 * 60 * GameRules.TicksPerSecond;

    /// <summary>The match time after the damage within which the extractor must be repaired.</summary>
    private const int RepairTicks = 3 * 60 * GameRules.TicksPerSecond;

    /// <summary>
    /// Sends Helium's technician into an extractor that lost 60 % of its hit points, which then
    /// regains more than 200/256 of them. Water separates the camps so an early ground attack
    /// cannot end the match before the repair scenario is ready.
    /// </summary>
    [Fact]
    public void ADamagedExtractorGetsRepaired()
    {
        CampBuildingSet camp = HeliumRoles.Resolve(GameSpriteFaction.Remnants).Camp;
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase,
            map: HeliumTestMap.Divided);
        while ((FindTechnician(match, camp) is null || FindExtractor(match, camp) is null) && match.CurrentTick < PreparationTicks)
        {
            HeliumTestMatch.AdvanceDecision(match);
        }

        Building extractor = Assert.IsType<Building>(FindExtractor(match, camp));
        Assert.NotNull(FindTechnician(match, camp));
        extractor.ApplyDamage(extractor.MaximumHitPoints * 6 / 10);
        int damagedHitPoints = extractor.HitPoints;

        bool sent = false;
        int end = match.CurrentTick + RepairTicks;
        while (extractor.HitPoints * 256 / extractor.MaximumHitPoints < 200 && match.CurrentTick < end)
        {
            HeliumTestMatch.AdvanceDecision(match);
            sent |= match.State.Map.Entities.OfType<MobileEntity>().Any(unit =>
                unit.OwnerId == HeliumTestMatch.HeliumPlayerId && unit.PendingActionKind == UnitActionKind.RepairBuilding &&
                unit.TargetEntityId == extractor.Id);
        }

        Assert.True(sent, "No technician was sent to the extractor.");
        Assert.True(extractor.HitPoints > damagedHitPoints, "The extractor was not repaired.");
        Assert.True(extractor.HitPoints * 256 / extractor.MaximumHitPoints >= 200);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets Helium's first living technician.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="camp">Helium's camp buildings.</param>
    /// <returns>The technician, or null.</returns>
    private static MobileEntity? FindTechnician(HeadlessMatch match, CampBuildingSet camp) =>
        match.State.Map.Entities.OfType<MobileEntity>().FirstOrDefault(unit =>
            unit.OwnerId == HeliumTestMatch.HeliumPlayerId && unit.DefinitionId == camp.TechnicianDefinitionId && unit.HitPoints > 0);

    /// <summary>Gets Helium's first operational extractor.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="camp">Helium's camp buildings.</param>
    /// <returns>The extractor, or null.</returns>
    private static Building? FindExtractor(HeadlessMatch match, CampBuildingSet camp) =>
        match.State.Map.Entities.OfType<Building>().FirstOrDefault(building =>
            building.OwnerId == HeliumTestMatch.HeliumPlayerId && building.DefinitionId == camp.OilExtractorDefinitionId &&
            building.State == StructureState.Operational);
}
