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

using GameApp.Application;
using GameApp.UI;
using GameCoreLib;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Draws the eight-slot lobby of a multiplayer or single-player session.
/// </summary>
internal sealed class MultiplayerLobbyRenderer : IDisposable
{
    private const int ButtonWidth = 310;
    private const int ButtonHeight = 48;
    private const int MatchOptionButtonWidth = 133;
    private const int MatchOptionValueViewWidth = 178;
    private const int MatchOptionButtonValueGap = 8;
    private const int MatchOptionGroupGap = 15;
    private const int MatchOptionGroupWidth =
        MatchOptionButtonWidth + MatchOptionButtonValueGap + MatchOptionValueViewWidth;
    private const int MatchOptionButtonPosX1 = 26;
    private const int MatchOptionButtonPosX2 = MatchOptionButtonPosX1 + MatchOptionGroupWidth + MatchOptionGroupGap;
    private const int MatchOptionButtonPosX3 = MatchOptionButtonPosX2 + MatchOptionGroupWidth + MatchOptionGroupGap;
    private const int MatchOptionValueViewPosX1 = MatchOptionButtonPosX1 + MatchOptionButtonWidth + MatchOptionButtonValueGap;
    private const int MatchOptionValueViewPosX2 = MatchOptionButtonPosX2 + MatchOptionButtonWidth + MatchOptionButtonValueGap;
    private const int MatchOptionValueViewPosX3 = MatchOptionButtonPosX3 + MatchOptionButtonWidth + MatchOptionButtonValueGap;
    private const float MatchOptionTextScale = 0.37f;
    private const int LobbyOptionCount = 11;
    private const int LobbyTableHeaderHeight = 34;
    private const int LobbyTableRowHeight = 34;
    private static readonly Rectangle LobbyTableRectangle = new(26, 74, 1228, 306);
    // The player-name column is narrower than the value it can hold, because a long human name
    // may overflow into the computer-player column, which is empty for exactly those slots.
    private static readonly int[] LobbyTableColumns =
        [0, 144, 220, 412, 590, 760, 1040, 1228];

    /// <summary>The zero-based table column holding the computer player of an AI slot.</summary>
    private const int AiColumn = 5;

    /// <summary>The zero-based table column holding the custom start position.</summary>
    private const int StartPositionColumn = 6;

    private static readonly MultiplayerLobbyField?[] Fields =
    [
        MultiplayerLobbyField.Control, MultiplayerLobbyField.TeamId, MultiplayerLobbyField.Faction,
        MultiplayerLobbyField.Color, null, MultiplayerLobbyField.Ai, MultiplayerLobbyField.StartPosition,
    ];

    private readonly int[] _lastPositions = new int[GameRules.MaximumPlayerCount];
    private readonly long[] _highlightUntil = new long[GameRules.MaximumPlayerCount];
    internal LobbyMapPicker Picker { get; } = new();

    /// <summary>Clears transient information on leaving a lobby.</summary>
    internal void Reset()
    {
        Picker.Close();
        Array.Clear(_lastPositions);
        Array.Clear(_highlightUntil);
    }

    private static readonly string[] LobbyActionLabels =
    [
        "RESOURCES",
        "AI SKILL",
        "MAX TECHLEVEL",
        "BUNKERS",
        "UNIT DATA",
        "OIL DEPOSITS",
        "FOG OF WAR",
        "VICTORY MODE",
        "MAP SELECTION",
        "START POSITIONS",
        "MAP PREVIEW",
        "START GAME",
        "BACK",
    ];

    private static readonly Rectangle[] LobbyActionRectangles =
    [
        new Rectangle(MatchOptionButtonPosX1, 414, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX1, 456, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX1, 498, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX1, 540, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX2, 414, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX2, 456, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX2, 498, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX2, 540, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX3, 414, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX3, 456, MatchOptionButtonWidth, 34),
        new Rectangle(MatchOptionButtonPosX3, 498, MatchOptionButtonWidth, 34),
        new Rectangle(26, 654, ButtonWidth, ButtonHeight),
        new Rectangle(944, 654, ButtonWidth, ButtonHeight),
    ];

    private static readonly Rectangle[] LobbyOptionValueRectangles =
    [
        new Rectangle(MatchOptionValueViewPosX1, 414, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX1, 456, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX1, 498, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX1, 540, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX2, 414, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX2, 456, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX2, 498, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX2, 540, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX3, 414, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX3, 456, MatchOptionValueViewWidth, 34),
        new Rectangle(MatchOptionValueViewPosX3, 498, MatchOptionValueViewWidth, 34),
    ];

    private readonly Texture2D _pixel;
    private readonly Texture2D _background;
    private readonly Texture2D _button;
    private readonly Texture2D _hoveredButton;
    private readonly GameSettings _settings;
    private readonly LobbyMapPreviewRenderer _mapPreviewRenderer = new();

    /// <summary>
    /// Creates the reusable lobby graphics.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    /// <param name="content">The content manager used to load the menu background.</param>
    /// <param name="settings">Applied visual preferences for the map preview.</param>
    internal MultiplayerLobbyRenderer(GraphicsDevice graphicsDevice, ContentManager content, GameSettings settings)
    {
        _settings = settings;
        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _background = content.Load<Texture2D>("IndustrialBackground");
        _button = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ButtonWidth,
            ButtonHeight,
            false);
        _hoveredButton = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ButtonWidth,
            ButtonHeight,
            true);
    }

    /// <summary>
    /// Gets one lobby action button.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based layout-only action index.</param>
    /// <returns>The action bounds.</returns>
    internal Rectangle GetLobbyActionBounds(UiMetrics metrics, int index)
    {
        Rectangle reference = (uint)index < LobbyActionRectangles.Length
            ? LobbyActionRectangles[index]
            : Rectangle.Empty;
        return IndustrialUiPrimitives.ScaleRectangle(metrics, reference);
    }

    /// <summary>
    /// Gets the lobby button that returns to the main menu.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The Back button bounds.</returns>
    internal Rectangle GetLobbyBackBounds(UiMetrics metrics) =>
        GetLobbyActionBounds(metrics, LobbyActionLabels.Length - 1);

    /// <summary>
    /// Gets the lobby button that starts the configured test match.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The Start Game button bounds.</returns>
    internal Rectangle GetLobbyStartGameBounds(UiMetrics metrics) =>
        GetLobbyActionBounds(metrics, LobbyOptionCount);

    /// <summary>
    /// Finds the match-option button under a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="mousePosition">The mouse position in screen coordinates.</param>
    /// <param name="option">The matching option when the method succeeds.</param>
    /// <returns><see langword="true"/> when a match-option button contains the position.</returns>
    internal static bool TryGetLobbyOption(
        UiMetrics metrics,
        Point mousePosition,
        out MultiplayerMatchOption option)
    {
        for (int index = 0; index < LobbyOptionCount; index++)
        {
            if (IndustrialUiPrimitives.ScaleRectangle(
                metrics,
                LobbyActionRectangles[index]).Contains(mousePosition) ||
                ValueBounds(metrics, (MultiplayerMatchOption)index).Contains(mousePosition))
            {
                option = (MultiplayerMatchOption)index;
                return true;
            }
        }

        option = default;
        return false;
    }

    /// <summary>
    /// Gets the lobby slot and editable field under a mouse position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="mousePosition">The mouse position in screen coordinates.</param>
    /// <returns>The slot and field, or <see langword="null"/> outside editable columns.</returns>
    internal static (int SlotId, MultiplayerLobbyField Field)? GetLobbyEditableCell(
        Viewport viewport,
        Point mousePosition,
        float displayScale)
    {
        var metrics = new UiMetrics(viewport, displayScale);
        for (int row = 0; row < GameRules.MaximumPlayerCount; row++)
        {
            for (int column = 0; column < Fields.Length; column++)
            {
                if (Fields[column] is { } field && CellBounds(metrics, row, column).Contains(mousePosition))
                {
                    return (row + 1, field);
                }
            }
        }

        return null;
    }

    /// <summary>Gets the same cell for painting and hit testing, including fractional display scales.</summary>
    private static Rectangle CellBounds(UiMetrics metrics, int row, int column)
    {
        Rectangle table = IndustrialUiPrimitives.ScaleRectangle(metrics, LobbyTableRectangle);
        int x = (int)(LobbyTableColumns[column] * metrics.Scale);
        int right = (int)(LobbyTableColumns[column + 1] * metrics.Scale);
        int top = LobbyTableHeaderHeight + row * LobbyTableRowHeight;
        int y = (int)(top * metrics.Scale);
        return new Rectangle(table.Left + x, table.Top + y, right - x,
            (int)((top + LobbyTableRowHeight) * metrics.Scale) - y);
    }

    /// <summary>Gets the inset field inside the selected cell.</summary>
    internal static Rectangle FieldBounds(UiMetrics metrics, int slotId, MultiplayerLobbyField field) =>
        IndustrialUiPrimitives.Inflate(CellBounds(metrics, slotId - 1, Array.IndexOf(Fields, field)),
            -metrics.ScalePixels(3));

    /// <summary>Gets the value control next to a match option label.</summary>
    internal static Rectangle ValueBounds(UiMetrics metrics, MultiplayerMatchOption option) =>
        IndustrialUiPrimitives.ScaleRectangle(metrics, LobbyOptionValueRectangles[(int)option]);

    /// <summary>
    /// Draws the eight-slot multiplayer lobby.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used to draw the lobby.</param>
    /// <param name="font">The lobby font.</param>
    /// <param name="view">The current lobby rendering data.</param>
    /// <param name="maps">The maps loaded for the lobby.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void DrawLobby(
        SpriteBatch spriteBatch,
        SpriteFont font,
        MultiplayerLobbyView view,
        MultiplayerMapCatalog maps,
        Point mousePosition,
        UiMetrics metrics)
    {
        Point pointer = mousePosition;
        string? previewName = null;
        if (Picker.IsOpen)
        {
            previewName = Picker.HoveredMap(metrics, pointer, maps.MapNames);
            mousePosition = new Point(-1, -1);
        }

        RenderableLevel? selectedMap = Picker.IsOpen || view.MatchOptions.IsPreviewMapVisible
            ? maps.FindMap(previewName ?? view.MatchOptions.MapSelection)
            : null;
        _mapPreviewRenderer.Prepare(spriteBatch, selectedMap,
            selectedMap?.ResolveStyle(_settings.TerrainStyle) ?? _settings.TerrainStyle);

        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        DrawBackground(spriteBatch, metrics.Viewport);
        IndustrialUiPrimitives.DrawCanvasCenteredText(
            spriteBatch,
            font,
            view.Heading,
            metrics,
            14,
            0.68f,
            IndustrialPalette.Accent);

        DrawLobbyTable(spriteBatch, font, view, mousePosition, metrics);
        Rectangle matchOptionsBounds = IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(26, 386, 928, 24));
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "MATCH OPTIONS",
            matchOptionsBounds,
            matchOptionsBounds.Y,
            0.35f * scale,
            IndustrialPalette.TextLabel);
        _mapPreviewRenderer.Draw(spriteBatch, font, _pixel, metrics);

        for (int index = 0; index < LobbyActionLabels.Length; index++)
        {
            Rectangle bounds = GetLobbyActionBounds(metrics, index);
            if (index < LobbyOptionCount)
            {
                DrawOption(spriteBatch, font, view, metrics, mousePosition, index, bounds);
                continue;
            }

            bool enabled = index != LobbyOptionCount || view.CanStartGame;
            UiPointer.Hand |= enabled && bounds.Contains(mousePosition);
            DrawButton(spriteBatch, font, LobbyActionLabels[index], bounds,
                bounds.Contains(mousePosition), scale, 0.48f, enabled);
        }

        if (Picker.IsOpen)
        {
            Picker.Draw(spriteBatch, font, _pixel, metrics, pointer, maps.MapNames, view.MatchOptions.MapSelection);
        }

        IndustrialUiPrimitives.DrawCanvasCenteredText(
            spriteBatch,
            font,
            Picker.IsOpen ? "Point to preview a map. Click to select it or press Esc to cancel." : view.StatusText,
            metrics,
            625,
            0.31f,
            new Color(156, 170, 166));
        spriteBatch.End();
    }

    /// <summary>
    /// Releases textures owned by the renderer.
    /// </summary>
    public void Dispose()
    {
        _mapPreviewRenderer.Dispose();
        _hoveredButton.Dispose();
        _button.Dispose();
    }

    /// <summary>
    /// Draws the shared darkened industrial background.
    /// </summary>
    private void DrawBackground(SpriteBatch spriteBatch, Viewport viewport)
    {
        spriteBatch.Draw(_background, new Rectangle(0, 0, viewport.Width, viewport.Height), new Color(120, 130, 130));
        spriteBatch.Draw(_pixel, new Rectangle(0, 0, viewport.Width, viewport.Height), new Color(1, 8, 12, 188));
    }

    /// <summary>Renders labels and values as one choice, leaving fixed and guest options read-only.</summary>
    private void DrawOption(SpriteBatch batch, SpriteFont font, MultiplayerLobbyView view, UiMetrics metrics,
        Point mouse, int index, Rectangle label)
    {
        var option = (MultiplayerMatchOption)index;
        Rectangle bounds = ValueBounds(metrics, option);
        bool enabled = view.IsHost && option != MultiplayerMatchOption.UnitData;
        bool hovered = enabled && (label.Contains(mouse) || bounds.Contains(mouse));
        UiPointer.Hand |= hovered;
        float scale = MatchOptionTextScale * metrics.Scale;
        string value = view.MatchOptions.GetDisplayValue(option);
        if (option != MultiplayerMatchOption.MapSelection) value = GameText.Get(value);

        ChoiceField.DrawText(batch, font, label, GameText.Get(LobbyActionLabels[index]), scale,
            hovered ? Color.White : IndustrialPalette.TextLabel);
        if (!enabled)
        {
            ChoiceField.DrawText(batch, font, bounds, value, scale, IndustrialPalette.TextMuted);
        }
        else if (option == MultiplayerMatchOption.MapSelection)
        {
            ChoiceField.DrawPanel(batch, _pixel, bounds, hovered);
            int width = bounds.Height;
            var arrow = new Rectangle(bounds.Right - width, bounds.Y, width, bounds.Height);
            bounds.Width -= width;
            ChoiceField.DrawText(batch, font, bounds, value, scale, IndustrialPalette.TextPrimary);
            batch.Draw(_pixel, arrow, hovered ? IndustrialPalette.Accent : IndustrialPalette.BorderInner);
            int radius = metrics.ScalePixels(5);
            for (int i = 0; i < radius; i++)
            {
                batch.Draw(_pixel, new Rectangle(arrow.Center.X - radius + i,
                    arrow.Center.Y - radius / 2 + i, 2 * (radius - i), 1), Color.White);
            }
        }
        else
        {
            bool? toggle = option switch
            {
                MultiplayerMatchOption.Bunkers => view.MatchOptions.BunkersEnabled,
                MultiplayerMatchOption.MapPreview => view.MatchOptions.IsPreviewMapVisible,
                _ => null,
            };
            ChoiceField.Draw(batch, font, _pixel, bounds, value, scale, hovered,
                option is MultiplayerMatchOption.MaximumTech or MultiplayerMatchOption.Resources, toggle);
        }
    }

    /// <summary>
    /// Draws the header and eight participant rows of the lobby table.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The lobby font.</param>
    /// <param name="view">The view supplying participant data.</param>
    /// <param name="mousePosition">The mouse position used to highlight an editable cell.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void DrawLobbyTable(
        SpriteBatch spriteBatch,
        SpriteFont font,
        MultiplayerLobbyView view,
        Point mousePosition,
        UiMetrics metrics)
    {
        float scale = metrics.Scale;
        Rectangle bounds = IndustrialUiPrimitives.ScaleRectangle(new UiMetrics(metrics.Viewport, scale),
            LobbyTableRectangle);
        int headerHeight = Math.Max(1, (int)(LobbyTableHeaderHeight * scale));
        string[] headings =
        [
            "CONTROL",
            "TEAM ID",
            "FACTION",
            "COLOR",
            "PLAYER NAME",
            "COMPUTER PLAYER",
            "START POSITION",
        ];
        spriteBatch.Draw(_pixel, bounds, new Color(5, 14, 20, 244));
        spriteBatch.Draw(_pixel, new Rectangle(bounds.X, bounds.Y, bounds.Width, headerHeight), new Color(22, 45, 55, 248));
        for (int column = 0; column < headings.Length; column++)
        {
            int cellX = bounds.X + (int)(LobbyTableColumns[column] * scale);
            int cellWidth = (int)((LobbyTableColumns[column + 1] - LobbyTableColumns[column]) * scale);
            ChoiceField.DrawText(spriteBatch, font, new Rectangle(cellX, bounds.Y, cellWidth, headerHeight),
                GameText.Get(headings[column]), 0.35f * scale, IndustrialPalette.TextLabel);
        }

        for (int index = 0; index < view.Players.Count; index++)
        {
            DrawLobbyPlayerRow(spriteBatch, font, view, metrics, mousePosition, index);
        }

        int lineThickness = Math.Max(1, (int)scale);
        for (int column = 1; column < LobbyTableColumns.Length - 1; column++)
        {
            int x = bounds.X + (int)(LobbyTableColumns[column] * scale);
            spriteBatch.Draw(_pixel, new Rectangle(x, bounds.Y, lineThickness, bounds.Height), new Color(43, 76, 87));
        }

        IndustrialUiPrimitives.DrawBorder(
            spriteBatch,
            _pixel,
            bounds,
            Math.Max(1, (int)(2 * scale)),
            new Color(75, 113, 124));
    }

    /// <summary>Displays controls only for fields editable by the local player.</summary>
    private void DrawLobbyPlayerRow(SpriteBatch batch, SpriteFont font, MultiplayerLobbyView view,
        UiMetrics metrics, Point mouse, int row)
    {
        MultiplayerLobbyPlayer player = view.Players[row];
        bool local = player.SlotId == view.LocalPlayerId;
        bool empty = player.PlayerType == MultiplayerLobbyPlayerType.Empty;
        Rectangle area = CellBounds(metrics, row, 0);
        area.Width = metrics.ScalePixels(LobbyTableRectangle.Width);
        batch.Draw(_pixel, area, row % 2 == 0 ? new Color(7, 23, 30) : new Color(10, 29, 37));
        if (local)
        {
            area.Width = metrics.ScalePixels(3);
            batch.Draw(_pixel, area, IndustrialPalette.Accent);
        }

        if (_lastPositions[row] != 0 && _lastPositions[row] != player.StartPosition)
        {
            _highlightUntil[row] = Environment.TickCount64 + 900;
        }
        _lastPositions[row] = player.StartPosition;

        for (int column = 0; column < (empty ? 1 : Fields.Length); column++)
        {
            var field = Fields[column];
            bool editable = field.HasValue && view.CanEdit(player.SlotId, field.Value);
            Rectangle cell = CellBounds(metrics, row, column);
            Rectangle bounds = IndustrialUiPrimitives.Inflate(cell, -metrics.ScalePixels(3));
            bool hovered = editable && cell.Contains(mouse);
            UiPointer.Hand |= hovered;
            string text = CellValue(view, player, column, editable, local);
            float scale = (column == AiColumn ? 0.32f : 0.37f) * metrics.Scale;
            Color? swatch = field == MultiplayerLobbyField.Color
                ? MultiplayerGameRenderer.GetPlayerColor(player.ColorIndex) : null;

            if (!editable)
            {
                if (swatch is Color color)
                {
                    int size = bounds.Height / 2;
                    batch.Draw(_pixel, new Rectangle(bounds.X + 4, bounds.Center.Y - size / 2, size, size), color);
                    bounds.X += size + 4;
                    bounds.Width -= size + 4;
                }
                ChoiceField.DrawText(batch, font, bounds, text, scale,
                    local ? IndustrialPalette.TextPrimary : IndustrialPalette.TextMuted);
            }
            else if (field == MultiplayerLobbyField.Control)
            {
                ChoiceField.DrawPanel(batch, _pixel, bounds, hovered);
                ChoiceField.DrawText(batch, font, bounds, text, scale,
                    hovered ? Color.White : new Color(166, 218, 228));
            }
            else
            {
                ChoiceField.Draw(batch, font, _pixel, bounds, text, scale, hovered,
                    numeric: field is MultiplayerLobbyField.TeamId or MultiplayerLobbyField.StartPosition,
                    swatch: swatch);
            }

            if (column == StartPositionColumn && Environment.TickCount64 < _highlightUntil[row] &&
                view.MatchOptions.StartPositions == MultiplayerStartPositionMode.Custom)
            {
                IndustrialUiPrimitives.DrawBorder(batch, _pixel, cell, metrics.ScalePixels(2), IndustrialPalette.Accent);
            }
        }
    }

    private static readonly string[] ColorNames =
        ["BLUE", "RED", "YELLOW", "DARK GREEN", "LIGHT GREEN", "LIGHT GRAY", "DARK GRAY", "VIOLET"];

    /// <summary>Explains the next action on a slot and shows only effective start assignments.</summary>
    private static string CellValue(MultiplayerLobbyView view, MultiplayerLobbyPlayer player,
        int column, bool editable, bool local)
    {
        switch (Fields[column])
        {
            case MultiplayerLobbyField.Control:
                if (editable && local) return GameText.Get(view.IsObserver ? "Play myself" : "Watch game");
                return GameText.Get(player.PlayerType switch
                {
                    MultiplayerLobbyPlayerType.Empty => editable ? "+ Add AI" : "EMPTY",
                    MultiplayerLobbyPlayerType.Ai => editable ? "- Remove AI" : "AI",
                    _ => "HUMAN",
                });
            case MultiplayerLobbyField.TeamId:
                return player.TeamId.ToString();
            case MultiplayerLobbyField.Faction:
                return player.Faction.ToString().ToUpperInvariant();
            case MultiplayerLobbyField.Color:
                return GameText.Get(ColorNames[player.ColorIndex]);
            case MultiplayerLobbyField.Ai:
                return view.GetAiDisplayName(player);
            case MultiplayerLobbyField.StartPosition:
                return view.MatchOptions.StartPositions == MultiplayerStartPositionMode.Custom
                    ? player.StartPosition.ToString()
                    : GameText.Get(view.MatchOptions.GetDisplayValue(MultiplayerMatchOption.StartPositions));
            default:
                return local ? player.PlayerName + " " + GameText.Get(view.IsObserver ? "(WATCHING)" : "(YOU)")
                    : player.PlayerName;
        }
    }

    /// <summary>
    /// Draws one industrial action button.
    /// </summary>
    private void DrawButton(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string label,
        Rectangle bounds,
        bool hovered,
        float scale,
        float labelScale = 0.48f,
        bool enabled = true)
    {
        Texture2D texture = enabled && hovered ? _hoveredButton : _button;
        spriteBatch.Draw(texture, bounds, enabled ? Color.White : new Color(105, 105, 105));
        label = GameText.Get(label);
        float textScale = Math.Min(labelScale * scale, (bounds.Width - 8 * scale) / font.MeasureString(label).X);
        Vector2 size = font.MeasureString(label) * textScale;
        Color textColor = !enabled
            ? new Color(130, 130, 130)
            : hovered
                ? Color.White
                : new Color(197, 213, 218);
        spriteBatch.DrawString(font, label, new Vector2(bounds.Center.X - size.X / 2, bounds.Center.Y - size.Y / 2), textColor, 0, Vector2.Zero, textScale, SpriteEffects.None, 0);
    }


}
