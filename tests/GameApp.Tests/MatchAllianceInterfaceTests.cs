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

using GameApp.Multiplayer;
using GameApp.Networking;
using GameApp.Sidebar;
using GameApp.UI;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies what the player sees of alliances and messages: the tiles of the alliance strip,
/// the news about them, the message feed, and the message line.
/// </summary>
public sealed class MatchAllianceInterfaceTests
{
    /// <summary>The strip lists the others still in the match, and tells bots from humans.</summary>
    [Fact]
    public void StripListsTheOtherActivePlayers()
    {
        LockstepGameState state = CreateState(
            (1, 1),
            (2, 2),
            (3, 1),
            (4, 3));
        MultiplayerLobbyPlayer[] players =
        [
            CreatePlayer(1, MultiplayerLobbyPlayerType.Human, "Me"),
            CreatePlayer(2, MultiplayerLobbyPlayerType.Human, "Friend"),
            CreatePlayer(3, MultiplayerLobbyPlayerType.Ai, "Ally Bot"),
            CreatePlayer(4, MultiplayerLobbyPlayerType.Ai, "Enemy Bot"),
            CreatePlayer(5, MultiplayerLobbyPlayerType.Empty, "Nobody"),
        ];

        IReadOnlyList<GameSidebarAllianceEntry> entries =
            GameSidebarAllianceView.Create(state.Match, localPlayerId: 1, players);

        Assert.Equal([2, 3, 4], entries.Select(entry => entry.PlayerId));
        Assert.Equal(GameSidebarAllianceStatus.None, entries[0].Status);
        Assert.Equal(GameSidebarAllianceStatus.Allied, entries[1].Status);
        Assert.Equal(GameSidebarAllianceStatus.None, entries[2].Status);
        Assert.True(entries[0].CanChange);
        Assert.True(entries[1].CanChange);
        Assert.False(entries[2].CanChange);
    }

    /// <summary>A tile is locked with its reason when a death match could not hold the alliance.</summary>
    [Fact]
    public void LastTwoPlayersOfADeathMatchCannotAlly()
    {
        LockstepGameState state = CreateState((1, 1), (2, 2));
        MultiplayerLobbyPlayer[] players =
        [
            CreatePlayer(1, MultiplayerLobbyPlayerType.Human, "Me"),
            CreatePlayer(2, MultiplayerLobbyPlayerType.Human, "Friend"),
        ];

        GameSidebarAllianceEntry entry =
            Assert.Single(GameSidebarAllianceView.Create(state.Match, localPlayerId: 1, players));

        Assert.False(entry.CanChange);
        Assert.Contains("one winner", entry.HoverText);
    }

    /// <summary>Each of the two declarations shows on the side it concerns.</summary>
    [Fact]
    public void StatusNamesTheDirectionOfAnOffer()
    {
        MultiplayerLobbyPlayer[] players =
        [
            CreatePlayer(1, MultiplayerLobbyPlayerType.Human, "Me"),
            CreatePlayer(2, MultiplayerLobbyPlayerType.Human, "Friend"),
        ];
        LockstepGameState sent = CreateState((1, 1), (2, 2), (3, 3));
        LockstepGameState received = CreateState((1, 1), (2, 2), (3, 3));
        sent.Match.DeclareAlliance(1, 2);
        received.Match.DeclareAlliance(2, 1);

        GameSidebarAllianceEntry sentEntry =
            Assert.Single(GameSidebarAllianceView.Create(sent.Match, localPlayerId: 1, players));
        GameSidebarAllianceEntry receivedEntry =
            Assert.Single(GameSidebarAllianceView.Create(received.Match, localPlayerId: 1, players));

        Assert.Equal(GameSidebarAllianceStatus.OfferSent, sentEntry.Status);
        Assert.True(sentEntry.HasDeclared);
        Assert.Contains("Friend", sentEntry.HoverText);
        Assert.Equal(GameSidebarAllianceStatus.OfferReceived, receivedEntry.Status);
        Assert.False(receivedEntry.HasDeclared);
        Assert.Contains("accept", receivedEntry.HoverText);
    }

    /// <summary>The news follows the alliance from offer to end, and is silent at the start.</summary>
    [Fact]
    public void NotifierReportsOnlyChanges()
    {
        LockstepGameState state = CreateState((1, 1), (2, 2), (3, 1));
        MultiplayerLobbyPlayer[] players =
        [
            CreatePlayer(1, MultiplayerLobbyPlayerType.Human, "Me"),
            CreatePlayer(2, MultiplayerLobbyPlayerType.Human, "Friend"),
            CreatePlayer(3, MultiplayerLobbyPlayerType.Ai, "Ally Bot"),
        ];
        var notifier = new MatchAllianceNotifier();
        var feed = new MatchMessageFeed();

        notifier.Update(state.Match, 1, players, feed);
        Assert.Empty(feed.Lines);

        state.Match.DeclareAlliance(2, 1);
        notifier.Update(state.Match, 1, players, feed);
        Assert.Equal(["Friend offers an alliance"], feed.Lines);

        notifier.Update(state.Match, 1, players, feed);
        Assert.Single(feed.Lines);

        state.Match.DeclareAlliance(1, 2);
        notifier.Update(state.Match, 1, players, feed);
        Assert.Equal("Allied with Friend", feed.Lines.Last());

        state.Match.EndAlliance(1, 2);
        notifier.Update(state.Match, 1, players, feed);
        Assert.Equal("The alliance with Friend has ended", feed.Lines.Last());
    }

    /// <summary>The player's own offer needs no news, nor does taking it back.</summary>
    [Fact]
    public void NotifierStaysSilentAboutOwnOffers()
    {
        LockstepGameState state = CreateState((1, 1), (2, 2));
        MultiplayerLobbyPlayer[] players =
        [
            CreatePlayer(1, MultiplayerLobbyPlayerType.Human, "Me"),
            CreatePlayer(2, MultiplayerLobbyPlayerType.Human, "Friend"),
        ];
        var notifier = new MatchAllianceNotifier();
        var feed = new MatchMessageFeed();
        notifier.Update(state.Match, 1, players, feed);

        state.Match.DeclareAlliance(1, 2);
        notifier.Update(state.Match, 1, players, feed);
        state.Match.EndAlliance(1, 2);
        notifier.Update(state.Match, 1, players, feed);

        Assert.Empty(feed.Lines);
    }

    /// <summary>The feed holds a few recent lines, and they leave on their own.</summary>
    [Fact]
    public void FeedDropsOldAndExpiredLines()
    {
        var feed = new MatchMessageFeed();
        for (int line = 0; line <= MatchMessageFeed.MaximumLineCount; line++)
        {
            feed.Add($"line {line}");
        }

        Assert.Equal(MatchMessageFeed.MaximumLineCount, feed.Lines.Count());
        Assert.Equal("line 1", feed.Lines.First());

        feed.Update(MatchMessageFeed.LineDuration - TimeSpan.FromSeconds(1));
        Assert.Equal(MatchMessageFeed.MaximumLineCount, feed.Lines.Count());

        feed.Update(TimeSpan.FromSeconds(1));
        Assert.Empty(feed.Lines);
    }

    /// <summary>A font throws on a missing glyph, so a remote message must never reach it raw.</summary>
    [Fact]
    public void FeedOnlyHoldsDrawableText()
    {
        var feed = new MatchMessageFeed();

        feed.Add("Grüße 你\n\u0007");

        Assert.Equal("Grüße ???", feed.Lines.Single());
        Assert.All(feed.Lines.Single(), character => Assert.True(MatchText.IsDrawable(character)));
    }

    /// <summary>Message width is bounded by the available space and character limit.</summary>
    [Fact]
    public void ChatInputFiltersAndLimitsItsText()
    {
        var input = new MatchChatInput();

        input.ApplyCharacter('ä');
        input.ApplyCharacter('\t');
        input.ApplyCharacter('\r');
        input.ApplyCharacter('你');
        Assert.Equal("ä", input.Buffer.Value);

        input.ApplyText(new string('x', MatchChatInput.MaximumLength + 10));
        Assert.Equal(MatchChatInput.MaximumLength, input.Buffer.Value.Length);
    }

    /// <summary>Confirming hands over the message and empties the line for the next one.</summary>
    [Fact]
    public void ChatInputHandsOverTheTrimmedMessage()
    {
        var input = new MatchChatInput();
        input.ApplyText("  hello  ");

        Assert.Equal("hello", input.TakeMessage());
        Assert.Equal(string.Empty, input.Buffer.Value);

        input.ApplyText("   ");
        Assert.Null(input.TakeMessage());
        Assert.Equal(string.Empty, input.Buffer.Value);
    }

    /// <summary>A received message is cut to the same length a local one could have.</summary>
    [Fact]
    public void ChatMessageRoundTripsAndIsCutToTheLimit()
    {
        var (shortType, shortReader) = LockstepNetworkProtocol.Open(LockstepNetworkProtocol.CreateChatMessage("Grüße"));
        using (shortReader)
        {
            Assert.Equal(NetworkMessageType.ChatMessage, shortType);
            Assert.Equal("Grüße", LockstepNetworkProtocol.ReadChatMessage(shortReader));
        }

        var (_, longReader) = LockstepNetworkProtocol.Open(
            LockstepNetworkProtocol.CreateChatMessage(new string('x', 1000)));
        using (longReader)
        {
            Assert.Equal(MatchChatInput.MaximumLength, LockstepNetworkProtocol.ReadChatMessage(longReader).Length);
        }
    }

    /// <summary>The alliance commands survive the wire with the addressed player intact.</summary>
    [Theory]
    [InlineData(GameCommandKind.DeclareAlliance)]
    [InlineData(GameCommandKind.EndAlliance)]
    public void AllianceCommandsRoundTrip(GameCommandKind kind)
    {
        GameCommand command = kind == GameCommandKind.DeclareAlliance
            ? GameCommand.DeclareAlliance(1, 7, otherPlayerId: 2)
            : GameCommand.EndAlliance(1, 7, otherPlayerId: 2);

        var (_, reader) = LockstepNetworkProtocol.Open(LockstepNetworkProtocol.CreateClientCommand(command));
        using (reader)
        {
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
        }
    }

    /// <summary>Faction-specific map icon index.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 98)]
    [InlineData(GameSpriteFaction.Ashborn, 99)]
    [InlineData(GameSpriteFaction.Mechanoids, 100)]
    public void TileIconFollowsTheFaction(GameSpriteFaction faction, int expectedIcon) =>
        Assert.Equal(expectedIcon, GameSidebarLayout.GetAllianceIconIndex(faction));

    /// <summary>The message line sits beside its button and never leaves a narrow viewport.</summary>
    [Theory]
    [InlineData(1280)]
    [InlineData(400)]
    public void MessageLineEndsAtTheSidebar(int viewportWidth)
    {
        var metrics = new UiMetrics(new Viewport(0, 0, viewportWidth, 720), 1f);

        Rectangle bounds = GameSidebarLayout.GetMessageInputBounds(metrics);
        Rectangle button = GameSidebarLayout.GetMainTileBounds(metrics, GameSidebarLayout.MessageRow);

        Assert.Equal(button.X, bounds.Right);
        Assert.Equal(button.Y, bounds.Y);
        Assert.True(bounds.X >= 0);
    }

    /// <summary>
    /// Creates a state with explicit teams.
    /// </summary>
    /// <param name="players">Player and team identifier pairs.</param>
    /// <returns>The configured state.</returns>
    private static LockstepGameState CreateState(params (int PlayerId, int TeamId)[] players)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            players.Select(player => player.PlayerId),
            randomSeed: 42);
        state.ConfigureMatch(
            players.ToDictionary(player => player.PlayerId, player => player.TeamId),
            MultiplayerVictoryMode.DeathMatch);
        return state;
    }

    /// <summary>
    /// Creates one lobby participant.
    /// </summary>
    /// <param name="slotId">The slot, which is also the player identifier.</param>
    /// <param name="type">Whether a human or a bot plays the slot.</param>
    /// <param name="name">The participant's name.</param>
    /// <returns>The participant.</returns>
    private static MultiplayerLobbyPlayer CreatePlayer(int slotId, MultiplayerLobbyPlayerType type, string name) =>
        new(slotId, type, slotId, GameSpriteFaction.Mechanoids, slotId - 1, name, isConnected: true);
}
