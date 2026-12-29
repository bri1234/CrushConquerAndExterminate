/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameAi.AiBotHelium.Military;
using GameCoreLib.Combat;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies squad formation, merging and assignment.</summary>
/// <remarks>The members are the Remnants' machine gunner 6, jeep 53 and Viper 54.</remarks>
public sealed class SquadTests
{
    /// <summary>The enemy weight of a match without allies.</summary>
    private const int EnemyWeight = 80;

    /// <summary>
    /// Rates the Viper, the jeep and the machine gunner against one Mechanoids robot as calculated by hand.
    /// </summary>
    /// <remarks>
    /// One robot 66 is a vehicle with 12 hit points per hundred and deals 397 against infantry and
    /// 158 against vehicles. The Viper covers 678 · 12 / 12 = 678, so 678 · 2000 / 158 = 8582;
    /// the jeep 159 · 1250 / 158 = 1257; the machine gunner 18 · 450 / 397 = 20. A damaged Viper
    /// with 200 hit points rates 678 · 200 / 158 = 858.
    /// </remarks>
    /// <param name="definitionId">The rated unit.</param>
    /// <param name="hitPoints">Its current hit points.</param>
    /// <param name="expected">The value calculated by hand.</param>
    [Theory]
    [InlineData(54, 2000, 8582)]
    [InlineData(53, 1250, 1257)]
    [InlineData(6, 450, 20)]
    [InlineData(54, 200, 858)]
    public void TheCounterValueUsesTheCurrentHitPoints(int definitionId, int hitPoints, long expected)
    {
        Assert.Equal(expected, SquadFormation.GetCounterValue(CreateMember(definitionId, hitPoints), CreateEnemy(66, 1)));
    }

    /// <summary>Takes the best counter first and a damaged unit after a healthy weaker one.</summary>
    [Fact]
    public void TheBestCounterIsTakenFirst()
    {
        SquadMember damagedViper = CreateMember(54, 200);
        SquadMember jeep = CreateMember(53);
        SquadMember viper = CreateMember(54);
        (Squad source, Dictionary<Guid, SquadMember> members) = CreateSource(damagedViper, jeep, viper);

        Assert.Equal(viper.Id, SquadFormation.TakeBest(source, CreateEnemy(66, 1), RegionGraph.AllMovementMask, members)?.Id);
        Assert.Equal(jeep.Id, SquadFormation.TakeBest(source, CreateEnemy(66, 1), RegionGraph.AllMovementMask, members)?.Id);
        Assert.Equal([damagedViper.Id], source.Members);
    }

    /// <summary>Takes <c>max(1, p · size / 100)</c> members in percent mode.</summary>
    /// <param name="percent">The share to take.</param>
    /// <param name="expected">The expected squad size out of five.</param>
    [Theory]
    [InlineData(100, 5)]
    [InlineData(50, 2)]
    [InlineData(10, 1)]
    public void ThePercentModeTakesItsShare(int percent, int expected)
    {
        (Squad source, Dictionary<Guid, SquadMember> members) = CreateSource(
            CreateMember(53), CreateMember(53), CreateMember(54), CreateMember(6), CreateMember(6));

        Squad? squad = SquadFormation.Form(source, CreateEnemy(66, 1), RegionGraph.AllMovementMask, percent, EnemyWeight, members);

        Assert.NotNull(squad);
        Assert.Equal(expected, squad.Count);
        Assert.Equal(5 - expected, source.Count);
        Assert.Equal(SquadState.Ready, squad.State);
    }

    /// <summary>Takes only members whose movement mask shares a bit with the requested one.</summary>
    [Fact]
    public void TheMovementMaskFiltersTheMembers()
    {
        SquadMember gunner = CreateMember(6);
        (Squad source, Dictionary<Guid, SquadMember> members) = CreateSource(CreateMember(53), gunner, CreateMember(54));

        Squad? squad = SquadFormation.Form(source, CreateEnemy(66, 1), RegionGraph.InfantryEdgeMask, 100, EnemyWeight, members);

        Assert.NotNull(squad);
        Assert.Equal([gunner.Id], squad.Members);
        Assert.Null(SquadFormation.Form(source, CreateEnemy(66, 1), RegionGraph.InfantryEdgeMask, 100, EnemyWeight, members));
    }

    /// <summary>Stops the balance mode at four members that outweigh the enemy, or takes everything against a strong one.</summary>
    /// <param name="enemyCount">The number of enemy robots.</param>
    /// <param name="expected">The expected squad size out of six jeeps.</param>
    [Theory]
    [InlineData(1, 4)]
    [InlineData(10, 6)]
    public void TheBalanceModeStopsWhenFourMembersOutweighTheEnemy(int enemyCount, int expected)
    {
        (Squad source, Dictionary<Guid, SquadMember> members) = CreateSource(
            [.. Enumerable.Range(0, 6).Select(_ => CreateMember(53))]);

        Squad? squad = SquadFormation.Form(source, CreateEnemy(66, enemyCount), RegionGraph.AllMovementMask, 0, EnemyWeight, members);

        Assert.NotNull(squad);
        Assert.Equal(expected, squad.Count);
    }

    /// <summary>
    /// Merges squads with the same main region: the one with the larger threat value goes into the
    /// other, on a tie the earlier one into the later one; escorts stay apart.
    /// </summary>
    [Fact]
    public void SquadsOfOneRegionMergeIntoTheOneWithTheSmallerThreat()
    {
        Squad strong = CreateSquad(regionId: 1, threatValue: 5);
        Squad weak = CreateSquad(regionId: 1, threatValue: 3);
        Squad elsewhere = CreateSquad(regionId: 2, threatValue: 9);
        Squad earlierTie = CreateSquad(regionId: 3, threatValue: 4);
        Squad laterTie = CreateSquad(regionId: 3, threatValue: 4);
        Squad escort = CreateSquad(regionId: 2, threatValue: 1);
        escort.State = SquadState.Escorting;
        Guid strongMember = strong.Members[0];
        Guid earlierMember = earlierTie.Members[0];
        List<Squad> squads = [strong, weak, elsewhere, earlierTie, laterTie, escort];

        SquadRoster.Merge(squads, [], new Squad(keepsWhenEmpty: true), _ => false);

        Assert.Equal([weak, elsewhere, laterTie, escort], squads);
        Assert.Contains(strongMember, weak.Members);
        Assert.Contains(earlierMember, laterTie.Members);
        Assert.Equal(1, escort.Count);
    }

    /// <summary>
    /// Lets a retreating squad without a squad in its region go into the reserve once it is home,
    /// and claim its region otherwise.
    /// </summary>
    [Fact]
    public void ARetreatingSquadAtHomeGoesIntoTheReserve()
    {
        var reserve = new Squad(keepsWhenEmpty: true);
        Squad home = CreateSquad(regionId: 1, threatValue: 5);
        Squad away = CreateSquad(regionId: 2, threatValue: 5);
        home.State = SquadState.Retreating;
        away.State = SquadState.Retreating;
        List<Squad> retreating = [home, away];

        Dictionary<int, Squad> holders = SquadRoster.Merge([], retreating, reserve, squad => squad == home);

        Assert.Equal([away], retreating);
        Assert.Equal(1, reserve.Count);
        Assert.Same(away, holders[2]);
        Assert.False(holders.ContainsKey(1));
    }

    /// <summary>
    /// Merges a retreating squad with the active squad of its region: the one with the larger
    /// threat value goes into the other, even when that is the retreating one.
    /// </summary>
    /// <param name="activeThreat">The threat value of the active squad.</param>
    /// <param name="retreatingThreat">The threat value of the retreating squad.</param>
    /// <param name="retreatingSurvives">Whether the retreating squad takes the other one.</param>
    [Theory]
    [InlineData(2, 9, false)]
    [InlineData(9, 2, true)]
    public void ARetreatingSquadMergesWithTheSquadOfItsRegion(int activeThreat, int retreatingThreat, bool retreatingSurvives)
    {
        Squad attacker = CreateSquad(regionId: 1, threatValue: activeThreat);
        Squad retreater = CreateSquad(regionId: 1, threatValue: retreatingThreat);
        retreater.State = SquadState.Retreating;
        List<Squad> active = [attacker];
        List<Squad> retreating = [retreater];

        Dictionary<int, Squad> holders = SquadRoster.Merge(active, retreating, new Squad(keepsWhenEmpty: true), _ => true);

        Squad survivor = retreatingSurvives ? retreater : attacker;
        Assert.Equal(2, survivor.Count);
        Assert.Same(survivor, holders[1]);
        Assert.Equal(retreatingSurvives ? [] : [attacker], active);
        Assert.Equal(retreatingSurvives ? [retreater] : [], retreating);
    }

    /// <summary>Lets members that join a squad on its route wait for the route, and only then.</summary>
    [Fact]
    public void MembersJoiningOnTheWayWaitForTheRoute()
    {
        Squad advancing = CreateSquad(regionId: 1, threatValue: 0);
        Squad joining = CreateSquad(regionId: 1, threatValue: 0);
        Squad resting = new(keepsWhenEmpty: true);
        Guid newcomer = joining.Members[0];
        advancing.StartRoute(7, new Point(40, 40), SquadState.Advancing);

        joining.MoveMembersTo(advancing);
        CreateSquad(regionId: 1, threatValue: 0).MoveMembersTo(resting);

        Assert.Equal([newcomer], advancing.UnroutedMembers);
        Assert.Empty(resting.UnroutedMembers);
        advancing.MarkMembersRouted();
        Assert.Empty(advancing.UnroutedMembers);
    }

    /// <summary>
    /// Keeps the largest approach momentum for 4 s, so that enemies that stop to fire still count
    /// as approaching in the decision their fire starts the retreat.
    /// </summary>
    [Fact]
    public void TheRecentMomentumKeepsThePeakForFourSeconds()
    {
        Squad squad = CreateSquad(regionId: 1, threatValue: 0);

        squad.ApproachMomentum = 9000;
        squad.RememberApproachMomentum(100);
        squad.ApproachMomentum = 5000;
        squad.RememberApproachMomentum(120);
        Assert.Equal(9000, squad.RecentApproachMomentum);

        squad.RememberApproachMomentum(100 + DamageMemory.RecentHitTicks + 1);
        Assert.Equal(5000, squad.RecentApproachMomentum);
    }

    /// <summary>Rates a target of the air group as calculated by hand.</summary>
    /// <remarks>
    /// The air group has 15 hit points per hundred, all aircraft, and deals 50 against vehicles.
    /// The target vehicle deals 40 against aircraft and has 800 hit points; its region holds six
    /// enemy units under a coverage of 3. So 15 · 40 / 15 = 40, 40 · 800 / 50 = 640, and
    /// 640 · 6 / 3 = 1280. Without enemy units in the region the value is 0.
    /// </remarks>
    /// <param name="enemyUnits">The enemy units in the target's region.</param>
    /// <param name="expected">The value calculated by hand.</param>
    [Theory]
    [InlineData(6, 1280)]
    [InlineData(0, 0)]
    public void TheAirTargetValueFollowsTheHandCalculation(int enemyUnits, long expected)
    {
        var forces = new CombatProfile();
        forces.Add(new Effectiveness(10, 50, 1, 30, 1), DamageClass.Aircraft, 1500);

        long value = SquadTargeting.GetAirTargetValue(forces, new Effectiveness(20, 20, 1, 1, 40),
            DamageClass.Vehicle, 800, enemyUnits, 3);

        Assert.Equal(expected, value);
    }

    /// <summary>Creates a member at full or given hit points.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="hitPoints">The current hit points, or null for full ones.</param>
    /// <returns>The member.</returns>
    private static SquadMember CreateMember(int definitionId, int? hitPoints = null)
    {
        int maximum = UnitDefinitionCatalog.Get(definitionId).MaximumHitPoints;
        return new SquadMember(Guid.NewGuid(), definitionId, 0, hitPoints ?? maximum, maximum, FixedVector2.FromPixels(0, 0));
    }

    /// <summary>Creates a source squad and the member values of a decision.</summary>
    /// <param name="members">The members in joining order.</param>
    /// <returns>The squad and the values by unit.</returns>
    private static (Squad Source, Dictionary<Guid, SquadMember> Members) CreateSource(params SquadMember[] members)
    {
        var source = new Squad(keepsWhenEmpty: true);
        foreach (SquadMember member in members)
        {
            source.Add(member.Id);
        }

        return (source, members.ToDictionary(member => member.Id));
    }

    /// <summary>Creates an active squad with one member in a region.</summary>
    /// <param name="regionId">The main region.</param>
    /// <param name="threatValue">The threat value of its last command.</param>
    /// <returns>The squad.</returns>
    private static Squad CreateSquad(int regionId, int threatValue)
    {
        var squad = new Squad(keepsWhenEmpty: false)
        {
            MainRegionId = regionId,
            ThreatValue = threatValue,
        };
        squad.Add(Guid.NewGuid());
        return squad;
    }

    /// <summary>Creates the raw profile of a group of equal enemy units.</summary>
    /// <param name="definitionId">The enemy unit.</param>
    /// <param name="count">The number of enemy units.</param>
    /// <returns>The profile.</returns>
    private static CombatProfile CreateEnemy(int definitionId, int count)
    {
        var enemy = new CombatProfile();
        for (int index = 0; index < count; index++)
        {
            CreateMember(definitionId).AddTo(enemy);
        }

        return enemy;
    }
}
