/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Military;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the base area, the home range of squads and the acceptance of milestone M4: the reserve answers a raid.</summary>
public sealed class DefenseTests
{
    /// <summary>The Mechanoids attack robot the raider uses.</summary>
    private const int RaiderRobotId = 66;

    /// <summary>The Mechanoids vehicle that guards the raider's camp and never moves out.</summary>
    private const int GuardId = 68;

    /// <summary>The number of guards, enough to outweigh the full force of the merged defenders.</summary>
    private const int GuardCount = 12;

    /// <summary>The match time within which the raid must be repelled and the defenders back in the reserve.</summary>
    private const int MaximumTicks = 150 * GameRules.TicksPerSecond;

    /// <summary>Widens the base rectangle around the headquarters by the headquarters' sight of 20 tiles.</summary>
    [Fact]
    public void TheBaseAreaReachesTwentyTilesBeyondTheRectangle()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase);
        HeliumTestMatch.AdvanceDecision(match);
        HomeDefense home = HeliumTestMatch.Player(match).Brain.Home;

        BaseRectangle rectangle = Assert.IsType<BaseRectangle>(home.Base);
        Assert.True(rectangle.Contains(new Point(18, 18)) && rectangle.Contains(new Point(22, 22)));
        Assert.True(home.IsInBaseArea(new Point(rectangle.Right + HomeDefense.ThreatRadiusInTiles, rectangle.Center.Y)));
        Assert.False(home.IsInBaseArea(new Point(rectangle.Right + HomeDefense.ThreatRadiusInTiles + 1, rectangle.Center.Y)));
    }

    /// <summary>
    /// Counts a squad across deep water as near home only when its units can cross the water, and
    /// never one 60 tiles or more from the base center.
    /// </summary>
    /// <param name="row">The row of the squad center.</param>
    /// <param name="movementMask">The movement bits of the members.</param>
    /// <param name="expected">Whether the squad is expected near home.</param>
    [Theory]
    [InlineData(40, 1, true)]
    [InlineData(75, 1, false)]
    [InlineData(75, 3, true)]
    [InlineData(90, 3, false)]
    public void ASquadIsNearHomeWithinSixtyReachableTiles(int row, int movementMask, bool expected)
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase, map: HeliumTestMap.Divided);
        HeliumTestMatch.AdvanceDecision(match);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        var squad = new Squad(keepsWhenEmpty: false)
        {
            Center = new Point(20, row),
            MainRegionId = brain.Regions!.GetRegionId(new Point(20, row)),
            AnyMovementMask = movementMask,
        };

        Assert.Equal(expected, MilitaryCommander.IsNearHome(squad, brain.Home));
    }

    /// <summary>
    /// Answers three robots that attack the barracks with a defense squad from the reserve, which
    /// destroys them while the barracks stands, and then goes back into the reserve.
    /// </summary>
    /// <remarks>
    /// Guards at the raider's camp keep Helium from following up with an attack of its own, which
    /// the reserve would launch against a weak camp.
    /// </remarks>
    [Fact]
    public void TheReserveRepelsARaidOnTheCamp()
    {
        CampBuildingSet camp = HeliumRoles.Resolve(GameSpriteFaction.Remnants).Camp;
        HeadlessMatch match = HeliumTestMatch.Create(
            startingForce: HeadlessStartingForce.DeployedBase,
            opponentAi: RaiderPlayerAiFactory.Select(camp.InfantryFactoryDefinitionId, RaiderRobotId));
        HeliumTestMatch.AdvanceDecision(match);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        for (int index = 0; index < 3; index++)
        {
            HeliumTestMatch.AddVehicle(match, HeliumTestMatch.HeliumPlayerId, 53, 14 + index * 2, 14);
            HeliumTestMatch.AddVehicle(match, HeliumTestMatch.HeliumPlayerId, 54, 14 + index * 2, 11);
            HeliumTestMatch.AddVehicle(match, HeliumTestMatch.OpponentPlayerId, RaiderRobotId, 22 + index * 2, 36);
        }

        for (int index = 0; index < GuardCount; index++)
        {
            HeliumTestMatch.AddVehicle(match, HeliumTestMatch.OpponentPlayerId, GuardId, 94 + index * 2, 108);
        }

        HashSet<Guid> robots = GetRaiders(match).Select(robot => robot.Id).ToHashSet();
        bool attackedRaider = false;
        while ((GetRaiders(match).Length > 0 || brain.Military.Roster.ActiveSquads.Count > 0) && match.CurrentTick < MaximumTicks)
        {
            HeliumTestMatch.AdvanceDecision(match);
            attackedRaider |= brain.Military.Roster.ActiveSquads.Any(squad =>
                squad.State == SquadState.Attacking && squad.CommandTargetId is Guid target && robots.Contains(target));
        }

        Assert.Empty(GetRaiders(match));
        Assert.True(attackedRaider, "No squad attacked a raider.");
        Assert.Empty(brain.Military.Roster.ActiveSquads);
        Assert.Contains(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == HeliumTestMatch.HeliumPlayerId && building.DefinitionId == camp.InfantryFactoryDefinitionId);
        Assert.True(brain.Military.Roster.Reserve.Count >= 6);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gets the raider's robots that still live.</summary>
    /// <param name="match">The running match.</param>
    /// <returns>The robots.</returns>
    private static Vehicle[] GetRaiders(HeadlessMatch match) =>
        match.State.Map.Entities.OfType<Vehicle>()
            .Where(vehicle => vehicle.OwnerId == HeliumTestMatch.OpponentPlayerId && vehicle.DefinitionId == RaiderRobotId && vehicle.HitPoints > 0)
            .ToArray();
}
