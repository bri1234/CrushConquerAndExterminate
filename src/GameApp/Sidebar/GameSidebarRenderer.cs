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

using GameApp.UI;
using GameCoreLib.SpriteFiles;
using GameCoreLib.Map;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Sidebar;

/// <summary>
/// Draws the scaled right-hand sidebar and its build submenu.
/// </summary>
internal sealed partial class GameSidebarRenderer : IDisposable
{
    /// <summary>
    /// The width and height of every sidebar tile in reference pixels.
    /// </summary>
    internal const int TileSize = GameSidebarLayout.TileSize;

    /// <summary>
    /// The number of rows containing fixed sidebar controls.
    /// </summary>
    internal const int TileCount = GameSidebarLayout.RowCount;

    /// <summary>
    /// The tint of a fixed button whose command the player has not unlocked yet.
    /// </summary>
    private static readonly Color LockedButtonTint = new(110, 110, 110);

    private readonly Dictionary<GameSpriteFaction, Texture2D> _backgrounds;

    private readonly GameSidebarRecycleMode _recycleMode = new();
    private readonly GameSidebarMinimapMode _minimapMode = new();
    private readonly GameSidebarPrototypeState _prototypeState = new();
    private bool _areCommandsAvailable = true;
    private PrototypeDesignStore? _productionDesigns;
    private readonly ContentManager _content;
    private GameSidebarIconSet? _iconSet;
    private GameSpriteFaction _iconFaction;
    private int? _openBuildCategoryRow;
    private int? _selectedPlacementDefinitionId;
    private GameMap? _productionMap;
    private PlayerProductionState? _productionPlayer;
    private IReadOnlyDictionary<GameSidebarProductionQueueKey, GameSidebarProductionQueueEntry>
        _productionQueue =
            new Dictionary<GameSidebarProductionQueueKey, GameSidebarProductionQueueEntry>();

    /// <summary>
    /// Creates the sidebar renderer.
    /// </summary>
    /// <param name="content">The game's content manager, which owns the background textures.</param>
    internal GameSidebarRenderer(ContentManager content)
    {
        ArgumentNullException.ThrowIfNull(content);
        _content = content;
        _backgrounds = new()
        {
            [GameSpriteFaction.Remnants] = content.Load<Texture2D>("Sidebar/RemnantsBackground"),
            [GameSpriteFaction.Ashborn] = content.Load<Texture2D>("Sidebar/AshbornBackground"),
            [GameSpriteFaction.Mechanoids] = content.Load<Texture2D>("Sidebar/MechanoidsBackground"),
        };
    }

    /// <summary>Gets the background for all tiles of the active faction.</summary>
    private Texture2D Background => _backgrounds[_iconFaction];

    /// <summary>
    /// Gets the viewport size available to the map after reserving the sidebar.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The map viewport size in screen pixels.</returns>
    internal static Point GetMapViewportSize(UiMetrics metrics) =>
        new(
            Math.Max(1, metrics.Viewport.Width - metrics.ScalePixels(TileSize)),
            Math.Max(1, metrics.Viewport.Height));

    /// <summary>
    /// Gets the bounds of the map area that does not include the sidebar.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The usable screen rectangle for map input.</returns>
    internal static Rectangle GetMapViewportBounds(UiMetrics metrics) =>
        new(metrics.Viewport.X, metrics.Viewport.Y, GetMapViewportSize(metrics).X, metrics.Viewport.Height);

    /// <summary>
    /// Gets the bounds of one permanent sidebar row.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based tile index.</param>
    /// <returns>The tile rectangle in screen coordinates.</returns>
    internal static Rectangle GetTileBounds(UiMetrics metrics, int index)
    {
        return GameSidebarLayout.GetMainTileBounds(metrics, index);
    }

    /// <summary>
    /// Gets how many background tiles are needed to cover the current viewport.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The number of visible sidebar tiles, including a partial final tile when needed.</returns>
    internal static int GetVisibleTileCount(UiMetrics metrics) =>
        GameSidebarLayout.GetVisibleRowCount(metrics);

    /// <summary>
    /// Gets the currently opened build-category row, if any.
    /// </summary>
    internal int? OpenBuildCategoryRow => _openBuildCategoryRow;

    /// <summary>
    /// Gets the building product currently selected for map placement.
    /// </summary>
    internal int? SelectedPlacementDefinitionId => _selectedPlacementDefinitionId;

    /// <summary>Gets whether the recycle command is active.</summary>
    internal bool IsRecycleModeActive => _recycleMode.IsActive;

    /// <summary>Deactivates the recycle command.</summary>
    internal void DeactivateRecycleMode() => _recycleMode.Deactivate();

    /// <summary>Gets whether the minimap is currently drawn.</summary>
    internal bool IsMinimapVisible => _minimapMode.IsVisible;

    /// <summary>Shows or hides the minimap, ignoring the request while it is locked.</summary>
    internal void ToggleMinimap() => _minimapMode.Toggle();

    /// <summary>
    /// Applies the current minimap unlock state of the local player.
    /// </summary>
    /// <param name="isAvailable">Whether the player's research unlocks the minimap.</param>
    internal void SetMinimapAvailable(bool isAvailable) => _minimapMode.SetAvailable(isAvailable);

    /// <summary>
    /// Applies whether the local player may command anything at all.
    /// </summary>
    /// <param name="isAvailable">Whether the local player takes part in the match.</param>
    /// <remarks>
    /// Somebody who only watches a match of computer players sees the economy of the slot they
    /// watch, so every build category would open and every product would look startable. The
    /// commands behind them go nowhere, which is why the buttons are locked rather than left
    /// to fail silently - and whatever a lock invalidates is closed here.
    /// </remarks>
    internal void SetCommandsAvailable(bool isAvailable)
    {
        _areCommandsAvailable = isAvailable;
        if (isAvailable)
        {
            return;
        }

        _openBuildCategoryRow = null;
        _isAllianceStripOpen = false;
        _prototypeState.Close();
        _recycleMode.Deactivate();
        _selectedPlacementDefinitionId = null;
    }

    /// <summary>
    /// Changes the product whose submenu icon is shown in the darker placement state.
    /// </summary>
    /// <param name="definitionId">The selected product definition, or <see langword="null"/>.</param>
    internal void SetSelectedPlacement(int? definitionId)
    {
        if (definitionId is int selectedDefinitionId)
        {
            ProductionDefinition definition = ProductionDefinitionCatalog.Get(selectedDefinitionId);
            if (!definition.RequiresPlacement)
            {
                throw new ArgumentException(
                    $"Product {selectedDefinitionId} does not require map placement.",
                    nameof(definitionId));
            }
        }

        _selectedPlacementDefinitionId = definitionId;
    }

    /// <summary>
    /// Configures the live simulation state used to hide locked submenu products.
    /// </summary>
    /// <param name="map">The current simulation map.</param>
    /// <param name="player">The local player's economy state.</param>
    /// <param name="orders">All current production orders of the running match.</param>
    /// <param name="prototypeDesigns">The prototype designs saved on the vehicle factories.</param>
    internal void SetProductionContext(
        GameMap map,
        PlayerProductionState player,
        IReadOnlyList<ProductionOrder> orders,
        PrototypeDesignStore prototypeDesigns)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(prototypeDesigns);
        _productionMap = map;
        _productionPlayer = player;
        _productionDesigns = prototypeDesigns;
        _productionQueue = GameSidebarProductionQueueView.Create(orders, player.PlayerId);
    }

    /// <summary>
    /// Handles a sidebar click without dispatching a game action.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <returns>Whether the click was inside the sidebar or its open submenu.</returns>
    internal bool ProcessClick(UiMetrics metrics, Point position)
    {
        return ProcessClick(metrics, position, out _, out _, out _, out _);
    }

    /// <summary>
    /// Handles a sidebar click and returns the selected visible product, when applicable.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="selection">Receives the selected product and its producer column.</param>
    /// <param name="prototypeAction">Receives the requested prototype command.</param>
    /// <param name="allianceChange">Receives the player whose alliance tile was clicked.</param>
    /// <param name="wasRejected">
    /// Receives whether a locked button or a visible product entry was hit that currently
    /// cannot be started.
    /// </param>
    /// <returns>Whether the click was inside the sidebar or its open submenu.</returns>
    internal bool ProcessClick(
        UiMetrics metrics,
        Point position,
        out GameSidebarProductSelection? selection,
        out GameSidebarPrototypeAction? prototypeAction,
        out GameSidebarAllianceEntry? allianceChange,
        out bool wasRejected)
    {
        selection = null;
        prototypeAction = null;
        allianceChange = null;
        wasRejected = false;
        if (GameSidebarLayout.TryGetMenuItem(
            metrics,
            position,
            out GameSidebarMenuItem item))
        {
            if (!_areCommandsAvailable && GameSidebarLayout.RequiresCommands(item.Kind))
            {
                // The click still counts as consumed. A locked button is part of the sidebar,
                // not a hole in it, so the press must not reach the map behind it - and it is
                // answered with the rejection feedback rather than the one for a taken action.
                wasRejected = true;
                return true;
            }

            if (item.Kind == GameSidebarMenuItemKind.Messages && !_areMessagesAvailable)
            {
                wasRejected = true;
                return true;
            }

            if (item.Kind == GameSidebarMenuItemKind.BuildCategory)
            {
                _hoverTracker.Reset();
                CloseAllianceAndMessagePanels();
                wasRejected = item.Row == GameSidebarPrototypeLayout.CategoryRow && IsPrototypeCategoryLocked;
                _openBuildCategoryRow = IsCategoryEmpty(item.Row) ||
                    _openBuildCategoryRow == item.Row
                    ? null
                    : item.Row;
                if (_openBuildCategoryRow != GameSidebarPrototypeLayout.CategoryRow)
                {
                    _prototypeState.Close();
                }
            }
            else if (item.Kind == GameSidebarMenuItemKind.Alliances)
            {
                ToggleAllianceStrip();
            }
            else if (item.Kind == GameSidebarMenuItemKind.Messages)
            {
                ToggleMessageInput();
            }
            else if (item.Kind == GameSidebarMenuItemKind.Recycle)
            {
                _recycleMode.Toggle();
            }
            else if (item.Kind == GameSidebarMenuItemKind.Minimap)
            {
                _minimapMode.Toggle();
            }

            return true;
        }

        if (TryGetAllianceEntry(metrics, position, out GameSidebarAllianceEntry allianceEntry, out _))
        {
            if (allianceEntry.CanChange)
            {
                allianceChange = allianceEntry;
            }
            else
            {
                wasRejected = true;
            }

            return true;
        }

        if (_openBuildCategoryRow == GameSidebarPrototypeLayout.CategoryRow)
        {
            return ProcessPrototypeClick(metrics, position, out prototypeAction, out wasRejected);
        }

        if (!TryGetSubmenuEntry(
            metrics,
            position,
            out GameSidebarProductEntry entry,
            out Guid? producerId,
            out _))
        {
            return false;
        }

        if (entry.CanStart)
        {
            selection = new GameSidebarProductSelection(entry.Definition, producerId);
        }
        else
        {
            wasRejected = true;
        }

        return true;
    }

    /// <summary>
    /// Handles a right-click and returns the queued unit product whose counter must decrease.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="selection">Receives the clicked product and its producer column.</param>
    /// <param name="prototypeAction">Receives the requested prototype command.</param>
    /// <returns>Whether the open submenu consumed the click on a unit product.</returns>
    internal bool ProcessRightClick(
        UiMetrics metrics,
        Point position,
        out GameSidebarProductSelection? selection,
        out GameSidebarPrototypeAction? prototypeAction)
    {
        selection = null;
        prototypeAction = null;
        if (_openBuildCategoryRow == GameSidebarPrototypeLayout.CategoryRow)
        {
            return ProcessPrototypeRightClick(metrics, position, out prototypeAction);
        }

        if (TryGetSubmenuEntry(
                metrics,
                position,
                out GameSidebarProductEntry entry,
                out Guid? producerId,
                out _) &&
            !entry.Definition.RequiresPlacement)
        {
            selection = new GameSidebarProductSelection(entry.Definition, producerId);
        }

        return selection is not null;
    }

    /// <summary>
    /// Finds the building that makes the product on the tile at a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The screen position to inspect.</param>
    /// <param name="producerId">Receives the building behind the product.</param>
    /// <returns>Whether a product tile with a producer lies at the position.</returns>
    internal bool TryGetProducerAt(UiMetrics metrics, Point position, out Guid producerId)
    {
        producerId = Guid.Empty;
        if (_openBuildCategoryRow == GameSidebarPrototypeLayout.CategoryRow)
        {
            return TryGetPrototypeFactoryAt(metrics, position, out producerId);
        }

        if (_productionMap is null ||
            _productionPlayer is null ||
            !TryGetSubmenuEntry(
                metrics,
                position,
                out GameSidebarProductEntry entry,
                out Guid? columnProducerId,
                out _))
        {
            return false;
        }

        Guid? resolvedId = columnProducerId ??
            new ProductionAvailabilityService(_productionMap)
                .FindDefaultProducer(_productionPlayer, entry.Definition)?.Id;
        if (resolvedId is not Guid id)
        {
            return false;
        }

        producerId = id;
        return true;
    }

    /// <summary>
    /// Finds the visible submenu product at a screen position inside the open category.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="entry">The matching visible product entry.</param>
    /// <param name="producerId">The producing building of the clicked column.</param>
    /// <param name="bounds">The matching visible icon bounds.</param>
    /// <returns>Whether an open submenu slot contains the position.</returns>
    private bool TryGetSubmenuEntry(
        UiMetrics metrics,
        Point position,
        out GameSidebarProductEntry entry,
        out Guid? producerId,
        out Rectangle bounds)
    {
        if (_openBuildCategoryRow is not int categoryRow)
        {
            entry = default;
            producerId = null;
            bounds = Rectangle.Empty;
            return false;
        }

        return GameSidebarSubmenuHitTester.TryGetEntry(
            GetSubmenu(categoryRow),
            categoryRow,
            metrics,
            position,
            out entry,
            out producerId,
            out bounds);
    }

    /// <summary>Selects the command atlas for a new match.</summary>
    internal void SetFaction(GameSpriteFaction faction)
    {
        CloseAllianceAndMessagePanels();
        _iconSet = new GameSidebarIconSet(_content.Load<Texture2D>($"Sidebar/{faction}Icons"));
        _iconFaction = faction;
        _openBuildCategoryRow = null;
        _hoverTracker.Reset();
    }

    /// <summary>
    /// Clears the current match and its icon selection.
    /// </summary>
    internal void ResetIcons()
    {
        _iconSet = null;
        _openBuildCategoryRow = null;
        CloseAllianceAndMessagePanels();
        _productionMap = null;
        _productionPlayer = null;
        _productionQueue =
            new Dictionary<GameSidebarProductionQueueKey, GameSidebarProductionQueueEntry>();
        _hoverTracker.Reset();
        _productionDesigns = null;
        _prototypeState.Close();
        _selectedPlacementDefinitionId = null;
        _recycleMode.Deactivate();
    }

    /// <summary>
    /// Draws the fixed sidebar and an optional visual build submenu.
    /// </summary>
    /// <param name="spriteBatch">The idle sprite batch used for the sidebar pass.</param>
    /// <param name="font">The font used by the production queue counters.</param>
    /// <param name="pixel">The one-pixel texture used by the progress bars.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(pixel);

        if (_iconSet is null)
        {
            return;
        }

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        int visibleTileCount = GetVisibleTileCount(metrics);
        for (int index = 0; index < visibleTileCount; index++)
        {
            Rectangle tileBounds = GetTileBounds(metrics, index);
            spriteBatch.Draw(Background, tileBounds, Color.White);
        }

        IReadOnlySet<int> visibleBuildCategoryRows = GetVisibleBuildCategoryRows();
        if (_openBuildCategoryRow is int openCategoryRow &&
            !visibleBuildCategoryRows.Contains(openCategoryRow))
        {
            _openBuildCategoryRow = null;
        }

        foreach (GameSidebarMenuItem item in GameSidebarLayout.MenuItems)
        {
            Rectangle tileBounds = GetTileBounds(metrics, item.Row);
            bool isLockedPrototypeButton =
                item.Row == GameSidebarPrototypeLayout.CategoryRow && IsPrototypeCategoryLocked;
            if (tileBounds.Bottom > metrics.Viewport.Y + metrics.Viewport.Height ||
                item.Kind == GameSidebarMenuItemKind.BuildCategory &&
                !visibleBuildCategoryRows.Contains(item.Row) &&
                !isLockedPrototypeButton)
            {
                continue;
            }

            bool isSelected = item.Kind == GameSidebarMenuItemKind.BuildCategory &&
                item.Row == _openBuildCategoryRow ||
                item.Kind == GameSidebarMenuItemKind.Recycle && _recycleMode.IsActive ||
                item.Kind == GameSidebarMenuItemKind.Minimap && _minimapMode.IsVisible ||
                item.Kind == GameSidebarMenuItemKind.Alliances && _isAllianceStripOpen ||
                item.Kind == GameSidebarMenuItemKind.Messages && _isMessageInputOpen;
            _iconSet.Draw(spriteBatch, item.IconIndex, tileBounds,
                IsButtonLocked(item.Kind) || isLockedPrototypeButton ? LockedButtonTint : Color.White, isSelected);
        }

        if (_isAllianceStripOpen)
        {
            DrawAllianceStrip(spriteBatch, font, pixel, metrics);
        }
        else if (_openBuildCategoryRow == GameSidebarPrototypeLayout.CategoryRow)
        {
            DrawPrototypeCategory(spriteBatch, font, pixel, metrics);
        }
        else if (_openBuildCategoryRow is int categoryRow)
        {
            DrawSubmenu(spriteBatch, font, pixel, metrics, categoryRow);
        }

        DrawHoverPopup(spriteBatch, font, pixel, metrics);
        spriteBatch.End();
    }

    /// <summary>
    /// Determines whether one fixed sidebar button is drawn in its locked state.
    /// </summary>
    /// <param name="kind">The button's visual role.</param>
    /// <returns>Whether the button currently refuses its interaction.</returns>
    private bool IsButtonLocked(GameSidebarMenuItemKind kind) => kind switch
    {
        GameSidebarMenuItemKind.Minimap => !_minimapMode.IsAvailable,
        GameSidebarMenuItemKind.Messages => !_areMessagesAvailable,
        _ => !_areCommandsAvailable && GameSidebarLayout.RequiresCommands(kind),
    };

    /// <summary>
    /// Determines whether one build category currently has nothing to open.
    /// </summary>
    /// <param name="categoryRow">The clicked build-category row.</param>
    /// <returns><see langword="true"/> when the category would open an empty submenu.</returns>
    private bool IsCategoryEmpty(int categoryRow) =>
        categoryRow == GameSidebarPrototypeLayout.CategoryRow
            ? GetPrototypeColumns().Count == 0
            : GetSubmenu(categoryRow).IsEmpty;

    /// <summary>
    /// Detaches the content-managed icons and resets the match state.
    /// </summary>
    public void Dispose()
    {
        ResetIcons();
    }

    /// <summary>
    /// Draws the populated physical slots of the opened first-level build submenu.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used by the production queue counters.</param>
    /// <param name="pixel">The one-pixel texture used by the progress bars.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="categoryRow">The selected build-category row.</param>
    private void DrawSubmenu(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics,
        int categoryRow)
    {
        GameSidebarSubmenu submenu = GetSubmenu(categoryRow);
        int columnCount = GameSidebarLayout.GetVisibleColumnCount(
            metrics,
            submenu.Columns.Count);
        for (int columnIndex = 0; columnIndex < columnCount; columnIndex++)
        {
            DrawSubmenuColumn(
                spriteBatch,
                font,
                pixel,
                metrics,
                categoryRow,
                columnIndex,
                submenu.Columns[columnIndex]);
        }
    }

    /// <summary>
    /// Draws all product tiles of one producer column and its column number.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used by the badges.</param>
    /// <param name="pixel">The one-pixel texture used by the progress bars.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="categoryRow">The selected build-category row.</param>
    /// <param name="columnIndex">The zero-based column position left of the sidebar.</param>
    /// <param name="column">The drawn producer column.</param>
    private void DrawSubmenuColumn(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics,
        int categoryRow,
        int columnIndex,
        GameSidebarProducerColumn column)
    {
        for (int slotIndex = 0; slotIndex < column.Cells.Count; slotIndex++)
        {
            Rectangle tileBounds = GameSidebarLayout.GetVisibleSubmenuTileBounds(
                metrics,
                categoryRow,
                slotIndex,
                columnIndex,
                column.Cells.Count);
            if (tileBounds.Bottom > metrics.Viewport.Y + metrics.Viewport.Height)
            {
                continue;
            }

            GameSidebarProductEntry entry = column.Cells[slotIndex];
            spriteBatch.Draw(Background, tileBounds, Color.White);

            Color tint = !entry.CanStart ||
                entry.Definition.DefinitionId == _selectedPlacementDefinitionId
                ? new Color(96, 96, 96)
                : Color.White;
            _iconSet!.Draw(spriteBatch, entry.IconIndex, tileBounds, tint);
            DrawProductionBadge(
                spriteBatch,
                font,
                pixel,
                tileBounds,
                column.ProducerId ?? Guid.Empty,
                entry.Definition.DefinitionId,
                metrics.Scale);
            if (slotIndex == 0 && column.ProducerId is not null)
            {
                DrawColumnNumber(
                    spriteBatch,
                    font,
                    pixel,
                    tileBounds,
                    column.ColumnNumber,
                    metrics.Scale);
            }
        }
    }

    /// <summary>
    /// Draws the producer-column number in the upper corner of the topmost column tile.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used by the column number.</param>
    /// <param name="pixel">The one-pixel texture used by the dark text panel.</param>
    /// <param name="tileBounds">The topmost product-icon bounds of the column.</param>
    /// <param name="columnNumber">The positive one-based column number.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    private static void DrawColumnNumber(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        Rectangle tileBounds,
        int columnNumber,
        float displayScale)
    {
        Rectangle bounds = GameSidebarProductionBadgeLayout.GetColumnNumberBounds(
            tileBounds,
            displayScale);
        string text = GameSidebarProductionBadgeLayout.GetColumnNumberText(columnNumber);
        Vector2 textSize = font.MeasureString(text);
        float textScale = bounds.Height / textSize.Y;
        int textWidth = (int)MathF.Ceiling(textSize.X * textScale);
        spriteBatch.Draw(
            pixel,
            GameSidebarProductionBadgeLayout.GetColumnNumberBackgroundBounds(
                bounds,
                textWidth,
                displayScale),
            GameSidebarProductionBadgeLayout.CounterBackgroundColor);
        Point textPosition = GameSidebarProductionBadgeLayout.GetColumnNumberTextPosition(
            bounds,
            textWidth);
        spriteBatch.DrawString(
            font,
            text,
            new Vector2(textPosition.X, textPosition.Y),
            GameSidebarProductionBadgeLayout.ColumnNumberColor,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }

    /// <summary>
    /// Draws the queue counter and the progress bar of one currently produced unit.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used by the queue counter.</param>
    /// <param name="pixel">The one-pixel texture used by the progress bar.</param>
    /// <param name="tileBounds">The complete product-icon bounds.</param>
    /// <param name="producerId">The producing building of the column.</param>
    /// <param name="definitionId">The product shown by the icon.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a queued prototype, or zero for a regular product.
    /// </param>
    private void DrawProductionBadge(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        Rectangle tileBounds,
        Guid producerId,
        int definitionId,
        float displayScale,
        int prototypeConfigurationWord = 0)
    {
        GameSidebarProductionQueueEntry queued = GameSidebarProductionQueueView.Get(
            _productionQueue,
            producerId,
            definitionId,
            prototypeConfigurationWord);
        if (queued.Count == 0)
        {
            return;
        }

        spriteBatch.Draw(
            pixel,
            GameSidebarProductionBadgeLayout.GetProgressBarBounds(tileBounds, displayScale),
            GameSidebarProductionBadgeLayout.ProgressBackgroundColor);
        spriteBatch.Draw(
            pixel,
            GameSidebarProductionBadgeLayout.GetProgressFillBounds(
                tileBounds,
                displayScale,
                queued.Progress),
            GameSidebarProductionBadgeLayout.ProgressColor);

        Rectangle counterBounds = GameSidebarProductionBadgeLayout.GetCounterBounds(
            tileBounds,
            displayScale);
        string text = GameSidebarProductionBadgeLayout.GetCounterText(queued.Count);
        Vector2 textSize = font.MeasureString(text);
        float textScale = counterBounds.Height / textSize.Y;
        spriteBatch.Draw(
            pixel,
            GameSidebarProductionBadgeLayout.GetCounterBackgroundBounds(
                counterBounds,
                (int)MathF.Ceiling(textSize.X * textScale),
                displayScale),
            GameSidebarProductionBadgeLayout.CounterBackgroundColor);
        spriteBatch.DrawString(
            font,
            text,
            new Vector2(counterBounds.X, counterBounds.Y),
            GameSidebarProductionBadgeLayout.CounterColor,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }

    /// <summary>
    /// Gets the current product rows and producer columns of one category.
    /// </summary>
    /// <param name="categoryRow">The build-category row.</param>
    /// <returns>The runtime-filtered submenu, or the unfiltered catalog without a live match.</returns>
    private GameSidebarSubmenu GetSubmenu(int categoryRow)
    {
        if (_productionMap is null || _productionPlayer is null)
        {
            IReadOnlyList<GameSidebarProductEntry> entries =
                GameSidebarProductCatalog.GetProducts(categoryRow, _iconFaction);
            return entries.Count == 0
                ? new GameSidebarSubmenu([])
                : new GameSidebarSubmenu(
                    [new GameSidebarProducerColumn(ProducerId: null, ColumnNumber: 0, entries)]);
        }

        return GameSidebarProductCatalog.GetSubmenu(
            categoryRow,
            _iconFaction,
            _productionMap,
            _productionPlayer);
    }

    /// <summary>
    /// Gets all build categories whose group icon can currently be displayed.
    /// </summary>
    private IReadOnlySet<int> GetVisibleBuildCategoryRows()
    {
        if (_productionMap is not null && _productionPlayer is not null)
        {
            HashSet<int> rows = GameSidebarProductCatalog.GetVisibleCategoryRows(
                _iconFaction,
                _productionMap,
                _productionPlayer).ToHashSet();
            if (GetPrototypeColumns().Count > 0)
            {
                rows.Add(GameSidebarPrototypeLayout.CategoryRow);
            }

            return rows;
        }

        return GameSidebarLayout.MenuItems
            .Where(item => item.Kind == GameSidebarMenuItemKind.BuildCategory)
            .Where(item => GameSidebarProductCatalog.GetProducts(item.Row, _iconFaction).Count > 0)
            .Select(item => item.Row)
            .ToHashSet();
    }
}
