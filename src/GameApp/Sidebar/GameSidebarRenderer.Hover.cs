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
/// Resolves and draws the delayed descriptions of sidebar product icons.
/// </summary>
internal sealed partial class GameSidebarRenderer
{
    private readonly GameSidebarHoverTracker _hoverTracker = new();

    /// <summary>
    /// Advances the hover state from the current match input.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The current pointer position.</param>
    /// <param name="elapsed">The non-negative elapsed interface time.</param>
    /// <param name="isEnabled">Whether the active match currently accepts hover input.</param>
    internal void UpdateHover(
        UiMetrics metrics,
        Point position,
        TimeSpan elapsed,
        bool isEnabled)
    {
        if (!isEnabled || !TryGetHoverTarget(metrics, position, out GameSidebarHoverTarget target))
        {
            _hoverTracker.Reset();
            return;
        }

        _hoverTracker.Update(target, elapsed);
    }

    /// <summary>
    /// Resolves the regular product, prototype module, or saved design below the pointer.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The current pointer position.</param>
    /// <param name="target">Receives the matching hover target.</param>
    /// <returns>Whether one populated product icon contains the position.</returns>
    private bool TryGetHoverTarget(
        UiMetrics metrics,
        Point position,
        out GameSidebarHoverTarget target)
    {
        target = default;
        if (TryGetLockedPrototypeHoverTarget(metrics, position, out target))
        {
            return true;
        }

        if (GameSidebarLayout.TryGetMenuItem(metrics, position, out GameSidebarMenuItem item))
        {
            // The first product or alliance tile occupies the space to the left of its open button.
            if (_openBuildCategoryRow == item.Row ||
                _isAllianceStripOpen && item.Kind == GameSidebarMenuItemKind.Alliances ||
                item.Kind == GameSidebarMenuItemKind.BuildCategory && !GetVisibleBuildCategoryRows().Contains(item.Row))
            {
                return false;
            }

            string label = item.Row switch
            {
                0 => "Infantry [I]",
                1 => "Vehicles [V]",
                2 => "Prototypes [C] - open a factory to design a vehicle",
                3 => "Aircraft [P]",
                4 => "Buildings [B]",
                5 => "Towers [T]",
                6 => "Walls [W]",
                GameSidebarLayout.AllianceRow => "Alliances [A] - select a player",
                GameSidebarLayout.MessageRow => _areMessagesAvailable ? "Chat [M] - Enter sends, Esc closes"
                    : "Chat requires another human player",
                12 => "Recycle [R] - select a building, right click to cancel",
                13 => _minimapMode.IsAvailable ? "Minimap [Tab] - click or drag to move the camera"
                    : GameSidebarHoverText.MinimapRequirement(_iconFaction),
                _ => "Game menu [Esc]",
            };
            if (!_areCommandsAvailable && GameSidebarLayout.RequiresCommands(item.Kind))
            {
                label = "Unavailable while watching";
            }

            target = new GameSidebarHoverTarget(GameSidebarHoverTargetKind.Menu, item.Row, Guid.Empty,
                GameText.Get(label), GetTileBounds(metrics, item.Row));
            return true;
        }

        if (_isAllianceStripOpen)
        {
            return TryGetAllianceHoverTarget(metrics, position, out target);
        }

        if (_openBuildCategoryRow is not int categoryRow)
        {
            return false;
        }

        if (categoryRow == GameSidebarPrototypeLayout.CategoryRow)
        {
            return TryGetPrototypeHoverTarget(metrics, position, out target);
        }

        if (!GameSidebarSubmenuHitTester.TryGetEntry(
                GetSubmenu(categoryRow),
                categoryRow,
                metrics,
                position,
                out GameSidebarProductEntry entry,
                out _,
                out Rectangle bounds))
        {
            return false;
        }

        target = new GameSidebarHoverTarget(
            GameSidebarHoverTargetKind.Product,
            entry.Definition.DefinitionId,
            Guid.Empty,
            GameSidebarHoverText.GetProductText(entry.Definition),
            bounds,
            GameSidebarHoverText.ProductActions(entry.Definition.RequiresPlacement));
        return true;
    }

    /// <summary>
    /// Resolves the dimmed prototype button below the pointer.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The current pointer position.</param>
    /// <param name="target">Receives the explaining hover target.</param>
    /// <returns>Whether the pointer rests on the dimmed button.</returns>
    private bool TryGetLockedPrototypeHoverTarget(
        UiMetrics metrics,
        Point position,
        out GameSidebarHoverTarget target)
    {
        target = default;
        if (!IsPrototypeCategoryLocked ||
            !GameSidebarLayout.TryGetMenuItem(metrics, position, out GameSidebarMenuItem item) ||
            item.Row != GameSidebarPrototypeLayout.CategoryRow)
        {
            return false;
        }

        target = new GameSidebarHoverTarget(
            GameSidebarHoverTargetKind.LockedPrototypeCategory,
            item.Row,
            Guid.Empty,
            GameSidebarHoverText.GetPrototypeRequirementText(_iconFaction),
            GetTileBounds(metrics, item.Row));
        return true;
    }

    /// <summary>
    /// Resolves a saved design or module icon inside the prototype category.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The current pointer position.</param>
    /// <param name="target">Receives the matching prototype hover target.</param>
    /// <returns>Whether one populated prototype icon contains the position.</returns>
    private bool TryGetPrototypeHoverTarget(
        UiMetrics metrics,
        Point position,
        out GameSidebarHoverTarget target)
    {
        target = default;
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
            if (slotIndex == 0)
            {
                target = new GameSidebarHoverTarget(GameSidebarHoverTargetKind.Configurator, columnIndex,
                    column.FactoryId, column.IsConfiguratorAvailable
                        ? GameText.Format("Factory {0} - open or close designer", column.ColumnNumber)
                        : GameSidebarHoverText.GetPrototypeRequirementText(_iconFaction),
                    GameSidebarPrototypeLayout.GetTileBounds(metrics, columnIndex, slotIndex));
                return true;
            }

            if (column.GetDesign(slotIndex - 1) is not PrototypeDesign design)
            {
                return false;
            }

            target = new GameSidebarHoverTarget(
                GameSidebarHoverTargetKind.PrototypeDesign,
                slotIndex - 1,
                column.FactoryId,
                GameSidebarHoverText.GetDesignText(design),
                GameSidebarPrototypeLayout.GetTileBounds(
                    metrics,
                    columnIndex,
                    slotIndex),
                GameSidebarHoverText.ProductActions(false));
            return true;
        }

        if (!_prototypeState.IsOpen || visibleColumnCount <= columns.Count)
        {
            return false;
        }

        int saveColumn = GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
            columns.Count, GameSidebarPrototypeLayout.ConfiguratorColumn.Save);
        if (TryGetConfiguratorSlot(metrics, saveColumn, PrototypeDesignStore.SlotCount, position, out int saveSlot))
        {
            target = new GameSidebarHoverTarget(GameSidebarHoverTargetKind.SaveDesign, saveSlot,
                _prototypeState.OpenFactoryId!.Value,
                GameText.Format("Save design in slot {0} (replaces previous design)", saveSlot + 1),
                GameSidebarPrototypeLayout.GetConfiguratorTileBounds(metrics, saveColumn, saveSlot));
            return true;
        }

        int chassisColumn = GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
            columns.Count,
            GameSidebarPrototypeLayout.ConfiguratorColumn.ChassisAndSupport);
        IReadOnlyList<int> chassisAndSupport = GetChassisAndSupportModules();
        if (TryGetConfiguratorSlot(
                metrics,
                chassisColumn,
                chassisAndSupport.Count,
                position,
                out int moduleSlot))
        {
            return CreateModuleHoverTarget(
                metrics,
                chassisColumn,
                moduleSlot,
                chassisAndSupport[moduleSlot],
                out target);
        }

        int weaponColumn = GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
            columns.Count,
            GameSidebarPrototypeLayout.ConfiguratorColumn.Weapons);
        IReadOnlyList<int> weapons = GameSidebarPrototypeCatalog.GetWeaponModules(_productionMap!, _productionPlayer!);
        return TryGetConfiguratorSlot(
                metrics,
                weaponColumn,
                weapons.Count,
                position,
                out moduleSlot) &&
            CreateModuleHoverTarget(
                metrics,
                weaponColumn,
                moduleSlot,
                weapons[moduleSlot],
                out target);
    }

    /// <summary>
    /// Creates one hover target from a prototype module-table entry.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="columnIndex">The configurator column containing the module.</param>
    /// <param name="slotIndex">The module slot inside its column.</param>
    /// <param name="moduleIndex">The module-table index.</param>
    /// <param name="target">Receives the created module target.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private static bool CreateModuleHoverTarget(
        UiMetrics metrics,
        int columnIndex,
        int slotIndex,
        int moduleIndex,
        out GameSidebarHoverTarget target)
    {
        PrototypeModule module = PrototypeModuleCatalog.Get(moduleIndex);
        target = new GameSidebarHoverTarget(
            GameSidebarHoverTargetKind.PrototypeModule,
            moduleIndex,
            Guid.Empty,
            GameSidebarHoverText.GetModuleText(module),
            GameSidebarPrototypeLayout.GetConfiguratorTileBounds(
                metrics,
                columnIndex,
                slotIndex));
        return true;
    }

    /// <summary>
    /// Draws the currently visible hover popup over all sidebar columns.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The small sidebar text font.</param>
    /// <param name="pixel">The one-pixel texture used by the panel.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void DrawHoverPopup(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics)
    {
        if (_hoverTracker.VisibleTarget is not GameSidebarHoverTarget target)
        {
            return;
        }

        string text = _hoverTracker.ShowDetails && target.Details is not null
            ? target.Text + "\n" + target.Details : target.Text;
        Vector2 textSize = font.MeasureString(text);
        float fit = Math.Min(1f, (metrics.Viewport.Width / metrics.Scale - 12) / Math.Max(1f, textSize.X));
        textSize *= fit;
        Rectangle panelBounds = GameSidebarHoverPopupLayout.GetPanelBounds(
            metrics,
            target.IconBounds,
            textSize);
        spriteBatch.Draw(pixel, panelBounds, GameSidebarHoverPopupLayout.BorderColor);
        spriteBatch.Draw(
            pixel,
            GameSidebarHoverPopupLayout.GetInteriorBounds(panelBounds, metrics.Scale),
            GameSidebarHoverPopupLayout.BackgroundColor);
        spriteBatch.DrawString(
            font,
            text,
            GameSidebarHoverPopupLayout.GetTextPosition(panelBounds, textSize, metrics.Scale),
            GameSidebarHoverPopupLayout.TextColor,
            0,
            Vector2.Zero,
            metrics.Scale * fit,
            SpriteEffects.None,
            0);
    }
}
