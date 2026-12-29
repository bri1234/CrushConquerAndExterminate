/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Military;
using GameCoreLib;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies the acceptance of milestone M5: Helium attacks, retreats and leaves a rear guard.</summary>
/// <remarks>
/// Both tests run on the cliff map, so the attack leaves Helium's region through the gap in the
/// cliff line and drives a route into the opponent's region. Helium gets Vipers and two jeeps
/// next to its camp, whose damage exceeds 20 times that of the basic infantry.
/// </remarks>
public sealed class AttackTests
{
    /// <summary>The Remnants' jeep.</summary>
    private const int JeepId = 53;

    /// <summary>The Remnants' Viper.</summary>
    private const int ViperId = 54;

    /// <summary>The Mechanoids heavy vehicle that deals 1901 against vehicles.</summary>
    private const int HeavyRobotId = 71;

    /// <summary>The number of heavy robots that ambush the attackers.</summary>
    private const int AmbushSize = 10;

    /// <summary>The distance in tiles beyond the squad center at which the ambush starts, outside the squad's radius of 12.</summary>
    private const int AmbushDistance = 16;

    /// <summary>The match time within which the camp must fall.</summary>
    private const int CampTicks = 8 * 60 * GameRules.TicksPerSecond;

    /// <summary>The match time within which the ambushed squad must retreat.</summary>
    private const int RetreatTicks = 5 * 60 * GameRules.TicksPerSecond;

    /// <summary>
    /// Sends the reserve along a route into the opponent's region, where it destroys every
    /// structure of the passive opponent's camp.
    /// </summary>
    [Fact]
    public void TheReserveDestroysAStaticCamp()
    {
        HeadlessMatch match = HeliumTestMatch.Create(startingForce: HeadlessStartingForce.DeployedBase, map: HeliumTestMap.Cliff);
        HeliumTestMatch.AdvanceDecision(match);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        AddAttackers(match, vipers: 4);

        bool advanced = false;
        while (GetOpponentStructures(match).Length > 0 && match.CurrentTick < CampTicks)
        {
            HeliumTestMatch.AdvanceDecision(match);
            advanced |= brain.Military.Roster.ActiveSquads.Any(squad => squad.State == SquadState.Advancing);
        }

        Assert.True(advanced, "No squad advanced along a route.");
        Assert.Empty(GetOpponentStructures(match));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Lets a squad of two Vipers and two jeeps retreat when heavy robots that drive at its
    /// Vipers meet it far from home, and leave half of it behind as a rear guard because the
    /// robots approach.
    /// </summary>
    /// <remarks>
    /// The squad's forces count twice, once as the squad and once in the friendly profile of its
    /// region: 2 · (2 · 678 + 2 · 159 + 2 · 18) = 3380 against vehicles. Ten robots deal
    /// 10 · 1901 · 80 % = 15208, a balance of −63, below the −50 that starts a retreat.
    /// </remarks>
    [Fact]
    public void AnAmbushedSquadRetreatsAndLeavesARearGuard()
    {
        HeadlessMatch match = HeliumTestMatch.Create(
            startingForce: HeadlessStartingForce.DeployedBase,
            map: HeliumTestMap.Cliff,
            opponentAi: RaiderPlayerAiFactory.Select(ViperId, HeavyRobotId));
        HeliumTestMatch.AdvanceDecision(match);
        HeliumBrain brain = HeliumTestMatch.Player(match).Brain;
        AddAttackers(match, vipers: 2);

        bool ambushed = false;
        bool retreated = false;
        bool coveredByRearGuard = false;
        while (!(retreated && coveredByRearGuard) && match.CurrentTick < RetreatTicks)
        {
            HeliumTestMatch.AdvanceDecision(match);
            SquadRoster roster = brain.Military.Roster;
            if (!ambushed && roster.ActiveSquads.FirstOrDefault(squad => !MilitaryCommander.IsNearHome(squad, brain.Home)) is Squad far)
            {
                Ambush(match, far.Center);
                ambushed = true;
            }

            retreated |= roster.RetreatingSquads.Count > 0;
            coveredByRearGuard |= roster.ActiveSquads.Any(squad => squad.State == SquadState.RearGuard);
        }

        Assert.True(ambushed, "No squad left the home range.");
        Assert.True(retreated, "The ambushed squad did not retreat.");
        Assert.True(coveredByRearGuard, "The retreat left no rear guard.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Gives Helium Vipers and two jeeps next to its camp.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="vipers">The number of Vipers.</param>
    private static void AddAttackers(HeadlessMatch match, int vipers)
    {
        for (int index = 0; index < vipers; index++)
        {
            HeliumTestMatch.AddVehicle(match, HeliumTestMatch.HeliumPlayerId, ViperId, 12 + index * 2, 12);
        }

        HeliumTestMatch.AddVehicle(match, HeliumTestMatch.HeliumPlayerId, JeepId, 12, 9);
        HeliumTestMatch.AddVehicle(match, HeliumTestMatch.HeliumPlayerId, JeepId, 14, 9);
    }

    /// <summary>Places the heavy robots in a row beyond a squad, seen from Helium's camp, just outside its radius.</summary>
    /// <param name="match">The running match.</param>
    /// <param name="center">The center tile of the squad.</param>
    private static void Ambush(HeadlessMatch match, Point center)
    {
        for (int index = 0; index < AmbushSize; index++)
        {
            int offset = index * 3 - AmbushSize * 3 / 2;
            HeliumTestMatch.AddVehicle(match, HeliumTestMatch.OpponentPlayerId, HeavyRobotId,
                Math.Clamp(center.X + AmbushDistance / 2 + offset, 1, 126), Math.Clamp(center.Y + AmbushDistance - offset / 2, 1, 126));
        }
    }

    /// <summary>Gets the opponent's standing structures.</summary>
    /// <param name="match">The running match.</param>
    /// <returns>The structures.</returns>
    private static Building[] GetOpponentStructures(HeadlessMatch match) =>
        match.State.Map.Entities.OfType<Building>()
            .Where(building => building.OwnerId == HeliumTestMatch.OpponentPlayerId && building.HitPoints > 0)
            .ToArray();
}
