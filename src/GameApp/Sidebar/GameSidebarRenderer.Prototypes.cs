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
using GameCoreLib.Production.Prototypes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Sidebar;

/// <summary>
/// Draws and operates the prototype configurator of the sidebar.
/// </summary>
internal sealed partial class GameSidebarRenderer
{
    private static readonly Color DisabledTint = new(96, 96, 96);

    /// <summary>
    /// Gets the prototype columns of the running match.
    /// </summary>
    /// <returns>One column per vehicle factory offering the configurator.</returns>
    private IReadOnlyList<GameSidebarPrototypeColumn> GetPrototypeColumns() =>
        _productionMap is null || _productionPlayer is null || _productionDesigns is null
            ? []
            : GameSidebarPrototypeCatalog.GetColumns(
                _productionMap,
                _productionPlayer,
                _productionDesigns);

    /// <summary>
    /// Gets whether the prototype button is drawn dimmed because no factory has a column yet.
    /// </summary>
    private bool IsPrototypeCategoryLocked =>
        _areCommandsAvailable &&
        _productionMap is not null &&
        _productionPlayer is not null &&
        GetPrototypeColumns().Count == 0;

    /// <summary>
    /// Draws the prototype root columns and the open configurator.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used by the counters and the capacity window.</param>
    /// <param name="pixel">The one-pixel texture used by the panels and bars.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void DrawPrototypeCategory(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics)
    {
        IReadOnlyList<GameSidebarPrototypeColumn> columns = GetPrototypeColumns();
        _prototypeState.CloseIfUnavailable(columns);
        int totalColumnCount = columns.Count + (_prototypeState.IsOpen
            ? GameSidebarPrototypeLayout.ConfiguratorColumnCount
            : 0);
        int visibleColumnCount = GameSidebarPrototypeLayout.GetVisibleColumnCount(
            metrics,
            totalColumnCount);
        for (int columnIndex = 0; columnIndex < columns.Count && columnIndex < visibleColumnCount;
            columnIndex++)
        {
            DrawHeading(spriteBatch, font, pixel, metrics,
                GameSidebarPrototypeLayout.GetTileBounds(metrics, columnIndex, 0), "Factory");
            DrawPrototypeRootColumn(
                spriteBatch,
                font,
                pixel,
                metrics,
                columnIndex,
                columns[columnIndex]);
        }

        if (!_prototypeState.IsOpen || visibleColumnCount <= columns.Count)
        {
            return;
        }

        DrawConfigurator(spriteBatch, font, pixel, metrics, columns.Count);
    }

    /// <summary>
    /// Draws the configurator button and the seven design slots of one factory.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used by the counters.</param>
    /// <param name="pixel">The one-pixel texture used by the bars.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="columnIndex">The zero-based column left of the sidebar.</param>
    /// <param name="column">The drawn factory column.</param>
    private void DrawPrototypeRootColumn(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics,
        int columnIndex,
        GameSidebarPrototypeColumn column)
    {
        for (int slotIndex = 0; slotIndex < GameSidebarPrototypeColumn.TileCount; slotIndex++)
        {
            Rectangle tileBounds = GameSidebarPrototypeLayout.GetTileBounds(
                metrics,
                columnIndex,
                slotIndex);
            if (tileBounds.Bottom > metrics.Viewport.Y + metrics.Viewport.Height)
            {
                return;
            }

            spriteBatch.Draw(Background, tileBounds, Color.White);
            if (slotIndex == 0)
            {
                bool isOpen = _prototypeState.OpenFactoryId == column.FactoryId;
                _iconSet!.Draw(spriteBatch, GameSidebarPrototypeLayout.ConfiguratorIconIndex,
                    tileBounds, column.IsConfiguratorAvailable ? Color.White : DisabledTint, isOpen);
                DrawColumnNumber(spriteBatch, font, pixel, tileBounds, column.ColumnNumber, metrics.Scale);
                continue;
            }

            if (column.GetDesign(slotIndex - 1) is not PrototypeDesign design)
            {
                continue;
            }

            _iconSet!.Draw(spriteBatch, design.SidebarIconIndex, tileBounds, Color.White);
            DrawSupportModuleIcons(spriteBatch, pixel, tileBounds, design, metrics.Scale);
            DrawProductionBadge(
                spriteBatch,
                font,
                pixel,
                tileBounds,
                column.FactoryId,
                GetChassisDefinitionId(design),
                metrics.Scale,
                design.ConfigurationWord);
        }
    }

    /// <summary>
    /// Draws one small icon per mounted support module on a design slot.
    /// </summary>
    /// <remarks>
    /// The icons use the green look a mounted module has in the configurator. The regular dark look
    /// is hardly visible at this size.
    /// </remarks>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="pixel">The one-pixel texture used by the dark icon backgrounds.</param>
    /// <param name="tileBounds">The complete design-slot bounds.</param>
    /// <param name="design">The saved design.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    private void DrawSupportModuleIcons(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        Rectangle tileBounds,
        PrototypeDesign design,
        float displayScale)
    {
        foreach (PrototypeModule module in design.Configuration.GetSupportModules())
        {
            Rectangle bounds = GameSidebarPrototypeLayout.GetSupportModuleIconBounds(
                tileBounds,
                displayScale,
                module.Index - PrototypeModuleCatalog.FirstSupportIndex);
            spriteBatch.Draw(pixel, bounds, GameSidebarProductionBadgeLayout.CounterBackgroundColor);
            _iconSet!.Draw(spriteBatch, module.SidebarIconIndex, bounds, Color.White);
        }
    }

    /// <summary>
    /// Draws the three configurator columns and the capacity window.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used by the capacity window.</param>
    /// <param name="pixel">The one-pixel texture used by the window panel.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="rootColumnCount">The number of factory columns left of the sidebar.</param>
    private void DrawConfigurator(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics,
        int rootColumnCount)
    {
        DrawSaveColumn(spriteBatch, font, pixel, metrics, rootColumnCount);
        DrawModuleColumn(
            spriteBatch,
            metrics,
            GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
                rootColumnCount,
                GameSidebarPrototypeLayout.ConfiguratorColumn.ChassisAndSupport),
            GetChassisAndSupportModules());
        DrawModuleColumn(
            spriteBatch,
            metrics,
            GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
                rootColumnCount,
                GameSidebarPrototypeLayout.ConfiguratorColumn.Weapons),
            GameSidebarPrototypeCatalog.GetWeaponModules(_productionMap!, _productionPlayer!));
        DrawCapacityWindow(spriteBatch, font, pixel, metrics, rootColumnCount);
        for (int i = 0; i < GameSidebarPrototypeLayout.ConfiguratorColumnCount; i++)
        {
            Rectangle tile = GameSidebarPrototypeLayout.GetConfiguratorTileBounds(metrics, rootColumnCount + i, 0);
            DrawHeading(spriteBatch, font, pixel, metrics, tile, i switch
            {
                0 => "Save",
                1 => "Modules",
                _ => "Weapons",
            });
        }
    }

    /// <summary>Labels the first tile of a factory or designer column.</summary>
    private static void DrawHeading(SpriteBatch batch, SpriteFont font, Texture2D pixel,
        UiMetrics metrics, Rectangle tile, string title)
    {
        int height = metrics.ScalePixels(18);
        var bounds = new Rectangle(tile.X, tile.Y - height, tile.Width, height);
        batch.Draw(pixel, bounds, IndustrialPalette.PanelHeaderFill);
        ChoiceField.DrawText(batch, font, bounds, GameText.Get(title), 0.8f * metrics.Scale, IndustrialPalette.TextPrimary);
    }

    /// <summary>
    /// Draws the seven design save buttons.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="rootColumnCount">The number of factory columns left of the sidebar.</param>
    private void DrawSaveColumn(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics,
        int rootColumnCount)
    {
        int columnIndex = GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
            rootColumnCount,
            GameSidebarPrototypeLayout.ConfiguratorColumn.Save);
        for (int slotIndex = 0; slotIndex < PrototypeDesignStore.SlotCount; slotIndex++)
        {
            Rectangle tileBounds = GameSidebarPrototypeLayout.GetConfiguratorTileBounds(
                metrics,
                columnIndex,
                slotIndex);
            if (tileBounds.Bottom > metrics.Viewport.Y + metrics.Viewport.Height)
            {
                return;
            }

            spriteBatch.Draw(Background, tileBounds, Color.White);
            _iconSet!.Draw(spriteBatch, GameSidebarPrototypeLayout.SaveIconIndex, tileBounds, Color.White);
            DrawColumnNumber(spriteBatch, font, pixel, tileBounds, slotIndex + 1, metrics.Scale);
        }
    }

    /// <summary>
    /// Draws one module column and marks the mounted and the unaffordable modules.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="columnIndex">The zero-based column left of the sidebar.</param>
    /// <param name="moduleIndices">The modules in configurator order.</param>
    private void DrawModuleColumn(
        SpriteBatch spriteBatch,
        UiMetrics metrics,
        int columnIndex,
        IReadOnlyList<int> moduleIndices)
    {
        for (int slotIndex = 0; slotIndex < moduleIndices.Count; slotIndex++)
        {
            Rectangle tileBounds = GameSidebarPrototypeLayout.GetConfiguratorTileBounds(
                metrics,
                columnIndex,
                slotIndex);
            if (tileBounds.Bottom > metrics.Viewport.Y + metrics.Viewport.Height)
            {
                return;
            }

            int moduleIndex = moduleIndices[slotIndex];
            PrototypeModule module = PrototypeModuleCatalog.Get(moduleIndex);
            spriteBatch.Draw(Background, tileBounds, Color.White);
            bool isMounted = IsMounted(moduleIndex);
            _iconSet!.Draw(spriteBatch, module.SidebarIconIndex, tileBounds,
                isMounted || CanMount(moduleIndex) ? Color.White : DisabledTint, isMounted);
        }
    }

    /// <summary>
    /// Draws the remaining load capacity and the price of the assembled design.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used by the text.</param>
    /// <param name="pixel">The one-pixel texture used by the panel.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="rootColumnCount">The number of factory columns left of the sidebar.</param>
    private void DrawCapacityWindow(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics,
        int rootColumnCount)
    {
        Rectangle bounds = GameSidebarPrototypeLayout.GetInfoWindowBounds(
            metrics,
            rootColumnCount);
        bounds.Y -= metrics.ScalePixels(18);
        if (bounds.Y < metrics.Viewport.Y || bounds.X < metrics.Viewport.X)
        {
            return;
        }

        spriteBatch.Draw(
            pixel,
            bounds,
            GameSidebarProductionBadgeLayout.CounterBackgroundColor);
        string text = GameSidebarPrototypeText.GetCapacityText(_prototypeState.Configuration);
        Vector2 textSize = font.MeasureString(text);
        float textScale = Math.Min(
            metrics.Scale,
            Math.Min(
                bounds.Height / textSize.Y,
                bounds.Width / Math.Max(textSize.X, 1f)));
        var textPosition = new Vector2(
            bounds.X,
            bounds.Y + Math.Max(0, (bounds.Height - textSize.Y * textScale) / 2f));
        spriteBatch.DrawString(
            font,
            text,
            textPosition,
            GameSidebarProductionBadgeLayout.CounterColor,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }

    /// <summary>
    /// Handles a left click inside the open prototype category.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="action">Receives the requested prototype command.</param>
    /// <param name="wasRejected">Receives whether a configurator button without modules was hit.</param>
    /// <returns>Whether the category consumed the click.</returns>
    private bool ProcessPrototypeClick(
        UiMetrics metrics,
        Point position,
        out GameSidebarPrototypeAction? action,
        out bool wasRejected)
    {
        action = null;
        wasRejected = false;
        IReadOnlyList<GameSidebarPrototypeColumn> columns = GetPrototypeColumns();
        _prototypeState.CloseIfUnavailable(columns);
        for (int columnIndex = 0; columnIndex < columns.Count; columnIndex++)
        {
            if (TryGetRootSlot(
                    metrics,
                    columnIndex,
                    GameSidebarPrototypeColumn.TileCount,
                    position,
                    out int slotIndex))
            {
                ProcessRootColumnClick(columns[columnIndex], slotIndex, out action, out wasRejected);
                return true;
            }
        }

        return _prototypeState.IsOpen &&
            ProcessConfiguratorClick(metrics, position, columns.Count, out action);
    }

    /// <summary>
    /// Handles a right click inside the open prototype category.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="action">Receives the requested prototype command.</param>
    /// <returns>Whether the category consumed the click.</returns>
    private bool ProcessPrototypeRightClick(
        UiMetrics metrics,
        Point position,
        out GameSidebarPrototypeAction? action)
    {
        action = null;
        IReadOnlyList<GameSidebarPrototypeColumn> columns = GetPrototypeColumns();
        for (int columnIndex = 0; columnIndex < columns.Count; columnIndex++)
        {
            if (!TryGetRootSlot(
                    metrics,
                    columnIndex,
                    GameSidebarPrototypeColumn.TileCount,
                    position,
                    out int slotIndex))
            {
                continue;
            }

            GameSidebarPrototypeColumn column = columns[columnIndex];
            if (slotIndex > 0 && column.GetDesign(slotIndex - 1) is not null)
            {
                action = new GameSidebarPrototypeAction(
                    GameSidebarPrototypeActionKind.DecreaseQuantity,
                    column.FactoryId,
                    slotIndex - 1);
            }

            return action is not null;
        }

        return false;
    }

    /// <summary>
    /// Finds the factory holding the saved design at a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The screen position to inspect.</param>
    /// <param name="factoryId">Receives the factory behind the design.</param>
    /// <returns>Whether a saved design lies at the position.</returns>
    private bool TryGetPrototypeFactoryAt(UiMetrics metrics, Point position, out Guid factoryId)
    {
        factoryId = Guid.Empty;
        IReadOnlyList<GameSidebarPrototypeColumn> columns = GetPrototypeColumns();
        for (int columnIndex = 0; columnIndex < columns.Count; columnIndex++)
        {
            if (!TryGetRootSlot(
                    metrics,
                    columnIndex,
                    GameSidebarPrototypeColumn.TileCount,
                    position,
                    out int slotIndex))
            {
                continue;
            }

            GameSidebarPrototypeColumn column = columns[columnIndex];
            if (slotIndex == 0 || column.GetDesign(slotIndex - 1) is null)
            {
                return false;
            }

            factoryId = column.FactoryId;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Applies a click on the configurator button or on one design slot.
    /// </summary>
    /// <param name="column">The clicked factory column.</param>
    /// <param name="slotIndex">The clicked tile inside the column.</param>
    /// <param name="action">Receives the requested prototype command.</param>
    /// <param name="wasRejected">Receives whether a configurator button without modules was hit.</param>
    private void ProcessRootColumnClick(
        GameSidebarPrototypeColumn column,
        int slotIndex,
        out GameSidebarPrototypeAction? action,
        out bool wasRejected)
    {
        action = null;
        wasRejected = false;
        if (slotIndex == 0)
        {
            if (!column.IsConfiguratorAvailable)
            {
                wasRejected = true;
                return;
            }

            if (_prototypeState.OpenFactoryId == column.FactoryId)
            {
                _prototypeState.Close();
                return;
            }

            _prototypeState.Open(
                column.FactoryId,
                GameSidebarPrototypeCatalog.GetPreselectedChassis(column.FactoryUpgradeLevel),
                GameSidebarPrototypeCatalog.GetPreselectedWeapon(_productionMap!, _productionPlayer!));
            return;
        }

        if (column.GetDesign(slotIndex - 1) is not null)
        {
            action = new GameSidebarPrototypeAction(
                GameSidebarPrototypeActionKind.StartProduct,
                column.FactoryId,
                slotIndex - 1);
        }
    }

    /// <summary>
    /// Applies a click on one of the three open configurator columns.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="rootColumnCount">The number of factory columns left of the sidebar.</param>
    /// <param name="action">Receives the requested prototype command.</param>
    /// <returns>Whether one configurator column consumed the click.</returns>
    private bool ProcessConfiguratorClick(
        UiMetrics metrics,
        Point position,
        int rootColumnCount,
        out GameSidebarPrototypeAction? action)
    {
        action = null;
        int saveColumn = GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
            rootColumnCount,
            GameSidebarPrototypeLayout.ConfiguratorColumn.Save);
        if (TryGetConfiguratorSlot(
                metrics,
                saveColumn,
                PrototypeDesignStore.SlotCount,
                position,
                out int saveSlot))
        {
            action = new GameSidebarPrototypeAction(
                GameSidebarPrototypeActionKind.SaveDesign,
                _prototypeState.OpenFactoryId!.Value,
                saveSlot,
                _prototypeState.Configuration.ToConfigurationWord());
            return true;
        }

        IReadOnlyList<int> chassisAndSupport = GetChassisAndSupportModules();
        if (TryGetConfiguratorSlot(
                metrics,
                saveColumn + 1,
                chassisAndSupport.Count,
                position,
                out int moduleSlot))
        {
            SelectChassisOrSupportModule(chassisAndSupport[moduleSlot], chassisAndSupport);
            return true;
        }

        IReadOnlyList<int> weapons = GameSidebarPrototypeCatalog.GetWeaponModules(_productionMap!, _productionPlayer!);
        if (!TryGetConfiguratorSlot(metrics, saveColumn + 2, weapons.Count, position, out int weaponSlot))
        {
            return false;
        }

        _prototypeState.SelectWeapon(weapons[weaponSlot]);
        return true;
    }

    /// <summary>
    /// Mounts the clicked chassis, or toggles the clicked support module.
    /// </summary>
    /// <param name="moduleIndex">The clicked module.</param>
    /// <param name="chassisAndSupport">The column contents in configurator order.</param>
    private void SelectChassisOrSupportModule(
        int moduleIndex,
        IReadOnlyList<int> chassisAndSupport)
    {
        if (PrototypeModuleCatalog.Get(moduleIndex).Kind == PrototypeModuleKind.Support)
        {
            _prototypeState.ToggleSupportModule(moduleIndex);
            return;
        }

        _prototypeState.SelectChassis(
            moduleIndex,
            chassisAndSupport
                .Where(candidate =>
                    PrototypeModuleCatalog.Get(candidate).Kind == PrototypeModuleKind.Support)
                .ToArray(),
            GameSidebarPrototypeCatalog.GetPreselectedWeapon(_productionMap!, _productionPlayer!));
    }

    /// <summary>
    /// Finds the tile of one factory root column containing a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="columnIndex">The zero-based column left of the sidebar.</param>
    /// <param name="tileCount">The number of tiles in the column.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="slotIndex">Receives the clicked tile index.</param>
    /// <returns>Whether one tile of the column contains the position.</returns>
    private static bool TryGetRootSlot(
        UiMetrics metrics,
        int columnIndex,
        int tileCount,
        Point position,
        out int slotIndex) =>
        TryGetSlot(
            metrics,
            GameSidebarPrototypeLayout.CategoryRow,
            columnIndex,
            tileCount,
            position,
            out slotIndex);

    /// <summary>
    /// Finds the tile of one configurator column containing a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="columnIndex">The zero-based column left of the sidebar.</param>
    /// <param name="tileCount">The number of tiles in the column.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="slotIndex">Receives the clicked tile index.</param>
    /// <returns>Whether one tile of the column contains the position.</returns>
    private static bool TryGetConfiguratorSlot(
        UiMetrics metrics,
        int columnIndex,
        int tileCount,
        Point position,
        out int slotIndex) =>
        TryGetSlot(
            metrics,
            GameSidebarPrototypeLayout.ConfiguratorRow,
            columnIndex,
            tileCount,
            position,
            out slotIndex);

    /// <summary>
    /// Finds the tile of one prototype column containing a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="categoryRow">The sidebar row the column starts on.</param>
    /// <param name="columnIndex">The zero-based column left of the sidebar.</param>
    /// <param name="tileCount">The number of tiles in the column.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="slotIndex">Receives the clicked tile index.</param>
    /// <returns>Whether one tile of the column contains the position.</returns>
    private static bool TryGetSlot(
        UiMetrics metrics,
        int categoryRow,
        int columnIndex,
        int tileCount,
        Point position,
        out int slotIndex)
    {
        for (slotIndex = 0; slotIndex < tileCount; slotIndex++)
        {
            Rectangle tileBounds = GameSidebarLayout.GetColumnTileBounds(
                metrics,
                categoryRow,
                slotIndex,
                columnIndex);
            if (tileBounds.Bottom <= metrics.Viewport.Y + metrics.Viewport.Height && tileBounds.Contains(position))
            {
                return true;
            }
        }

        slotIndex = 0;
        return false;
    }

    /// <summary>
    /// Gets the chassis and support modules of the factory whose configurator is open.
    /// </summary>
    /// <returns>The column contents in configurator order.</returns>
    private IReadOnlyList<int> GetChassisAndSupportModules()
    {
        foreach (GameSidebarPrototypeColumn column in GetPrototypeColumns())
        {
            if (column.FactoryId == _prototypeState.OpenFactoryId)
            {
                return GameSidebarPrototypeCatalog.GetChassisAndSupportModules(
                    column.FactoryUpgradeLevel);
            }
        }

        return [];
    }

    /// <summary>
    /// Determines whether one module is part of the assembled design.
    /// </summary>
    /// <param name="moduleIndex">The module-table index.</param>
    /// <returns><see langword="true"/> when the module is currently mounted.</returns>
    private bool IsMounted(int moduleIndex)
    {
        PrototypeConfiguration configuration = _prototypeState.Configuration;
        return PrototypeModuleCatalog.Get(moduleIndex).Kind switch
        {
            PrototypeModuleKind.Chassis =>
                PrototypeModuleCatalog.GetChassisIndex(configuration.ChassisSize) == moduleIndex,
            PrototypeModuleKind.Weapon => configuration.WeaponIndex == moduleIndex,
            _ => configuration.HasSupportModule(moduleIndex),
        };
    }

    /// <summary>
    /// Determines whether one module still fits onto the assembled design.
    /// </summary>
    /// <param name="moduleIndex">The module-table index.</param>
    /// <returns><see langword="true"/> when the module can be mounted.</returns>
    private bool CanMount(int moduleIndex)
    {
        PrototypeConfiguration configuration = _prototypeState.Configuration;
        return PrototypeModuleCatalog.Get(moduleIndex).Kind switch
        {
            PrototypeModuleKind.Chassis => true,
            PrototypeModuleKind.Weapon => configuration.CanSelectWeapon(moduleIndex),
            _ => configuration.CanEnableSupportModule(moduleIndex),
        };
    }

    /// <summary>
    /// Gets the chassis entity definition one saved design produces.
    /// </summary>
    /// <param name="design">The saved design.</param>
    /// <returns>The entity-definition identifier of the finished vehicle.</returns>
    private int GetChassisDefinitionId(PrototypeDesign design) =>
        PrototypeChassisResolver.GetDefinitionId(design.Configuration, _productionPlayer!.Faction);
}
