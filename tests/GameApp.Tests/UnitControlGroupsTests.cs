/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameApp.GameScreen;
using GameApp.UI;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies the numbered unit groups and the keys that address them.</summary>
public sealed class UnitControlGroupsTests
{
    private static readonly Guid First = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Second = new("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Third = new("00000000-0000-0000-0000-000000000003");

    /// <summary>A group keeps what was stored in it, in the order it was given.</summary>
    [Fact]
    public void GroupKeepsItsMembersInOrder()
    {
        var groups = new UnitControlGroups();

        groups.Assign(3, [First, Second]);

        Assert.Equal([First, Second], groups.Get(3));
    }

    /// <summary>Every group starts out empty and stays independent of the others.</summary>
    [Fact]
    public void GroupsAreIndependentAndStartEmpty()
    {
        var groups = new UnitControlGroups();

        groups.Assign(0, [First]);
        groups.Assign(9, [Second]);

        Assert.Equal([First], groups.Get(0));
        Assert.Equal([Second], groups.Get(9));
        for (int group = 1; group < UnitControlGroups.GroupCount - 1; group++)
        {
            Assert.Empty(groups.Get(group));
        }
    }

    /// <summary>Storing again replaces the group instead of adding to it.</summary>
    [Fact]
    public void StoringAgainReplacesTheGroup()
    {
        var groups = new UnitControlGroups();
        groups.Assign(1, [First, Second]);

        groups.Assign(1, [Third]);

        Assert.Equal([Third], groups.Get(1));
    }

    /// <summary>Storing nothing empties the group.</summary>
    [Fact]
    public void StoringNothingEmptiesTheGroup()
    {
        var groups = new UnitControlGroups();
        groups.Assign(1, [First]);

        groups.Assign(1, []);

        Assert.Empty(groups.Get(1));
    }

    /// <summary>A unit named twice is stored once.</summary>
    [Fact]
    public void DuplicatesAreStoredOnce()
    {
        var groups = new UnitControlGroups();

        groups.Assign(2, [First, Second, First]);

        Assert.Equal([First, Second], groups.Get(2));
    }

    /// <summary>Units that no longer live are dropped from every group.</summary>
    [Fact]
    public void LostUnitsAreDroppedFromEveryGroup()
    {
        var groups = new UnitControlGroups();
        groups.Assign(4, [First, Second, Third]);
        groups.Assign(5, [Second]);

        groups.RemoveMissing(new HashSet<Guid> { First, Third });

        Assert.Equal([First, Third], groups.Get(4));
        Assert.Empty(groups.Get(5));
    }

    /// <summary>A unit reports the group it was stored in.</summary>
    [Fact]
    public void UnitReportsItsGroup()
    {
        var groups = new UnitControlGroups();
        groups.Assign(6, [First, Second]);

        Assert.Equal(6, groups.FindGroup(Second));
        Assert.Null(groups.FindGroup(Third));
    }

    /// <summary>A unit stored in several groups reports the lowest of them.</summary>
    [Fact]
    public void UnitInSeveralGroupsReportsTheLowest()
    {
        var groups = new UnitControlGroups();
        groups.Assign(8, [First]);
        groups.Assign(2, [First]);

        Assert.Equal(2, groups.FindGroup(First));
    }

    /// <summary>A unit that was lost reports no group any more.</summary>
    [Fact]
    public void LostUnitReportsNoGroup()
    {
        var groups = new UnitControlGroups();
        groups.Assign(1, [First]);

        groups.RemoveMissing(new HashSet<Guid>());

        Assert.Null(groups.FindGroup(First));
    }

    /// <summary>Clearing empties every group at once.</summary>
    [Fact]
    public void ClearingEmptiesEveryGroup()
    {
        var groups = new UnitControlGroups();
        groups.Assign(0, [First]);
        groups.Assign(7, [Second]);

        groups.Clear();

        Assert.Empty(groups.Get(0));
        Assert.Empty(groups.Get(7));
    }

    /// <summary>A group outside the ten digits is refused.</summary>
    /// <param name="group">The invalid group number.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(UnitControlGroups.GroupCount)]
    public void InvalidGroupIsRefused(int group)
    {
        var groups = new UnitControlGroups();

        Assert.Throws<ArgumentOutOfRangeException>(() => groups.Get(group));
        Assert.Throws<ArgumentOutOfRangeException>(() => groups.Assign(group, [First]));
    }

    /// <summary>Every digit of both key rows addresses its own group.</summary>
    /// <param name="key">The pressed digit key.</param>
    /// <param name="expectedGroup">The group the key addresses.</param>
    [Theory]
    [InlineData(Keys.D0, 0)]
    [InlineData(Keys.D5, 5)]
    [InlineData(Keys.D9, 9)]
    [InlineData(Keys.NumPad0, 0)]
    [InlineData(Keys.NumPad5, 5)]
    [InlineData(Keys.NumPad9, 9)]
    public void DigitRecallsItsGroup(Keys key, int expectedGroup)
    {
        Assert.True(UnitControlGroups.TryGetControlGroupInput(
            Press(key),
            out int group,
            out bool isAssignment));
        Assert.Equal(expectedGroup, group);
        Assert.False(isAssignment);
    }

    /// <summary>Control with a digit stores instead of recalling.</summary>
    [Fact]
    public void ControlWithADigitStores()
    {
        Assert.True(UnitControlGroups.TryGetControlGroupInput(
            Press(Keys.D4, Keys.LeftControl),
            out int group,
            out bool isAssignment));
        Assert.Equal(4, group);
        Assert.True(isAssignment);
    }

    /// <summary>A digit held together with Alt or Shift is left alone.</summary>
    /// <param name="modifier">The modifier held with the digit.</param>
    [Theory]
    [InlineData(Keys.LeftAlt)]
    [InlineData(Keys.RightAlt)]
    [InlineData(Keys.LeftShift)]
    [InlineData(Keys.RightShift)]
    public void DigitWithAnotherModifierIsIgnored(Keys modifier)
    {
        Assert.False(UnitControlGroups.TryGetControlGroupInput(
            Press(Keys.D4, modifier),
            out _,
            out _));
    }

    /// <summary>A digit that was already down does not address its group again.</summary>
    [Fact]
    public void HeldDigitDoesNotRepeat()
    {
        var keyboard = new KeyboardEdge(
            new KeyboardState(Keys.D4),
            new KeyboardState(Keys.D4));

        Assert.False(UnitControlGroups.TryGetControlGroupInput(keyboard, out _, out _));
    }

    /// <summary>Any other key addresses no group.</summary>
    [Fact]
    public void OtherKeysAddressNoGroup()
    {
        Assert.False(UnitControlGroups.TryGetControlGroupInput(
            Press(Keys.Space),
            out _,
            out _));
    }

    /// <summary>Creates a keyboard edge with one newly pressed key and its modifiers.</summary>
    /// <param name="key">The newly pressed key.</param>
    /// <param name="modifiers">The modifiers held with it.</param>
    /// <returns>The keyboard edge to test with.</returns>
    private static KeyboardEdge Press(Keys key, params Keys[] modifiers) =>
        new(new KeyboardState([key, .. modifiers]), new KeyboardState(modifiers));
}
