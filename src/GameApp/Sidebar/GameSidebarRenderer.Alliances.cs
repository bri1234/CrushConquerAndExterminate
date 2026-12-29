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
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Sidebar;

/// <summary>
/// Draws and hit-tests the alliance strip and owns the state of the message button.
/// </summary>
internal sealed partial class GameSidebarRenderer
{
    /// <summary>The height of the player-color bar along the bottom of a tile, in reference pixels.</summary>
    private const int AllianceColorBarHeight = 4;

    /// <summary>The scale of the marker of an unanswered offer, relative to the interface scale.</summary>
    private const float AllianceMarkerScale = 0.6f;

    private static readonly Color AllianceMarkerColor = new(255, 214, 92);

    private IReadOnlyList<GameSidebarAllianceEntry> _allianceEntries = [];
    private bool _isAllianceStripOpen;
    private bool _isMessageInputOpen;
    private bool _areMessagesAvailable;

    /// <summary>Gets whether the message line is open and receives the keyboard.</summary>
    internal bool IsMessageInputOpen => _isMessageInputOpen;

    /// <summary>Closes the message line.</summary>
    internal void CloseMessageInput() => _isMessageInputOpen = false;

    /// <summary>
    /// Applies the tiles of the alliance strip.
    /// </summary>
    /// <param name="entries">The other players still in the match.</param>
    internal void SetAllianceEntries(IReadOnlyList<GameSidebarAllianceEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _allianceEntries = entries;
    }

    /// <summary>
    /// Applies whether a message could reach anybody.
    /// </summary>
    /// <param name="isAvailable">Whether a second human takes part in the match.</param>
    internal void SetMessagesAvailable(bool isAvailable)
    {
        _areMessagesAvailable = isAvailable;
        if (!isAvailable)
        {
            _isMessageInputOpen = false;
        }
    }

    /// <summary>Opens or closes the alliance strip; only one panel is open at a time.</summary>
    private void ToggleAllianceStrip()
    {
        bool open = !_isAllianceStripOpen;
        CloseSidebarPanels();
        _isAllianceStripOpen = open;
    }

    /// <summary>Opens or closes the message line; only one panel is open at a time.</summary>
    private void ToggleMessageInput()
    {
        bool open = !_isMessageInputOpen;
        CloseSidebarPanels();
        _isMessageInputOpen = open;
    }

    /// <summary>Closes the alliance strip, the message line, and any open build category.</summary>
    private void CloseSidebarPanels()
    {
        _hoverTracker.Reset();
        CloseAllianceAndMessagePanels();
        _openBuildCategoryRow = null;
        _prototypeState.Close();
    }

    /// <summary>Closes the alliance strip and the message line.</summary>
    private void CloseAllianceAndMessagePanels()
    {
        _isAllianceStripOpen = false;
        _isMessageInputOpen = false;
    }

    /// <summary>
    /// Finds the alliance tile at a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The screen position to inspect.</param>
    /// <param name="entry">Receives the tile's player.</param>
    /// <param name="bounds">Receives the tile's bounds.</param>
    /// <returns>Whether the open strip has a tile at the position.</returns>
    private bool TryGetAllianceEntry(
        UiMetrics metrics,
        Point position,
        out GameSidebarAllianceEntry entry,
        out Rectangle bounds)
    {
        if (_isAllianceStripOpen)
        {
            for (int index = 0; index < _allianceEntries.Count; index++)
            {
                bounds = GameSidebarLayout.GetColumnTileBounds(metrics, GameSidebarLayout.AllianceRow, 0, index);
                if (bounds.Contains(position))
                {
                    entry = _allianceEntries[index];
                    return true;
                }
            }
        }

        entry = default;
        bounds = Rectangle.Empty;
        return false;
    }

    /// <summary>
    /// Resolves the alliance tile below the pointer for the delayed popup.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The current pointer position.</param>
    /// <param name="target">Receives the matching hover target.</param>
    /// <returns>Whether a tile contains the position.</returns>
    private bool TryGetAllianceHoverTarget(
        UiMetrics metrics,
        Point position,
        out GameSidebarHoverTarget target)
    {
        if (!TryGetAllianceEntry(metrics, position, out GameSidebarAllianceEntry entry, out Rectangle bounds))
        {
            target = default;
            return false;
        }

        target = new GameSidebarHoverTarget(
            GameSidebarHoverTargetKind.Alliance,
            entry.PlayerId,
            Guid.Empty,
            entry.HoverText,
            bounds);
        return true;
    }

    /// <summary>
    /// Draws the open alliance strip left of its sidebar button.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font of the offer marker.</param>
    /// <param name="pixel">The one-pixel texture of the color bar.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void DrawAllianceStrip(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics)
    {
        for (int index = 0; index < _allianceEntries.Count; index++)
        {
            GameSidebarAllianceEntry entry = _allianceEntries[index];
            Rectangle bounds = GameSidebarLayout.GetColumnTileBounds(metrics, GameSidebarLayout.AllianceRow, 0, index);
            int iconIndex = GameSidebarLayout.GetAllianceIconIndex(entry.Faction);
            spriteBatch.Draw(Background, bounds, Color.White);
            _iconSet!.Draw(spriteBatch, iconIndex, bounds,
                entry.CanChange ? Color.White : LockedButtonTint, entry.HasDeclared);

            int barHeight = metrics.ScalePixels(AllianceColorBarHeight);
            spriteBatch.Draw(
                pixel,
                new Rectangle(bounds.X, bounds.Bottom - barHeight, bounds.Width, barHeight),
                MultiplayerGameRenderer.GetPlayerColor(entry.ColorIndex));

            string? marker = entry.Status switch
            {
                GameSidebarAllianceStatus.OfferSent => "->",
                GameSidebarAllianceStatus.OfferReceived => "<-",
                _ => null,
            };
            if (marker is not null)
            {
                spriteBatch.DrawString(
                    font,
                    marker,
                    new Vector2(bounds.X + metrics.ScalePixels(3), bounds.Y),
                    AllianceMarkerColor,
                    0,
                    Vector2.Zero,
                    AllianceMarkerScale * metrics.Scale,
                    SpriteEffects.None,
                    0);
            }
        }
    }
}
