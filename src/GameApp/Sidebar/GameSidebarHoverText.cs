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

using System.Globalization;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameApp.Sidebar;

/// <summary>Creates the compact descriptions used by sidebar hover popups.</summary>
internal static class GameSidebarHoverText
{
    /// <summary>
    /// Creates the name and price text of one regular product.
    /// </summary>
    /// <param name="definition">The represented production definition.</param>
    /// <returns>The product name followed by its price.</returns>
    internal static string GetProductText(ProductionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{GameText.Get(definition.DisplayName)} {definition.Cost}");
    }

    /// <summary>
    /// Creates the text explaining what the dimmed prototype button is waiting for.
    /// </summary>
    /// <param name="faction">The local player's faction.</param>
    /// <returns>The two buildings to upgrade and the building that upgrades them.</returns>
    internal static string GetPrototypeRequirementText(GameSpriteFaction faction)
    {
        string factory = ProductionDefinitionCatalog.Get(
            ProductionDefinitionCatalog.Get(
                PrototypeChassisResolver.GetDefinitionId(faction, PrototypeChassisSize.Small))
            .ProducerDefinitionId).DisplayName;
        string weapons = GetBuildingName(faction, UpgradeEffectResolver.IsFactionWideWeaponsBuilding);
        string research = GetBuildingName(faction, UpgradeEffectResolver.IsResearchBuilding);
        return GameText.Format(
            "Prototypes: {0} upgrades {1} and {2} to level {3}",
            GameText.Get(research), GameText.Get(factory), GameText.Get(weapons),
            PrototypeUnlockService.FirstConfiguratorLevel);
    }

    /// <summary>
    /// Creates the name, price, and weight text of one prototype module.
    /// </summary>
    /// <param name="module">The represented prototype module.</param>
    /// <returns>The module name followed by its price, weight, and what it does.</returns>
    internal static string GetModuleText(PrototypeModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        string text = string.Create(
            CultureInfo.InvariantCulture,
            $"{GameText.Get(module.Name)} {module.Cost} {module.Weight}");
        return module.Kind == PrototypeModuleKind.Weapon &&
            PrototypeWeaponCatalog.TryGet(module.Index, out PrototypeWeaponDefinition? weapon)
            ? $"{text} {GetRoleText(weapon)}"
            : text;
    }

    /// <summary>
    /// Creates the role text of one upper assembly.
    /// </summary>
    /// <param name="weapon">The represented upper assembly.</param>
    /// <returns>The role, with its range or capacity where one is worth knowing.</returns>
    internal static string GetRoleText(PrototypeWeaponDefinition weapon)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        return weapon.Role switch
        {
            PrototypeWeaponRole.Weapon => GameText.Format("Weapon {0}", GetRangeInTiles(weapon)),
            PrototypeWeaponRole.Transport => string.Create(
                CultureInfo.InvariantCulture,
                $"Transport {weapon.TransportCapacity}"),
            PrototypeWeaponRole.Repair => GameText.Get("Repair"),
            PrototypeWeaponRole.Radar => "Radar",
            PrototypeWeaponRole.Jammer => GameText.Get("Jammer"),
            PrototypeWeaponRole.Berserker => GameText.Get("Frenzy"),
            PrototypeWeaponRole.Shield => GameText.Get("Shield"),
            _ => throw new ArgumentOutOfRangeException(nameof(weapon)),
        };
    }

    /// <summary>
    /// Gets the name of the one building of a faction that matches a building rule.
    /// </summary>
    /// <param name="faction">The building's faction.</param>
    /// <param name="isMatch">The rule identifying the building's definition.</param>
    /// <returns>The display name of the matching definition.</returns>
    private static string GetBuildingName(GameSpriteFaction faction, Func<int, bool> isMatch) =>
        ProductionDefinitionCatalog.All
            .Single(definition => definition.Faction == faction && isMatch(definition.DefinitionId))
            .DisplayName;

    /// <summary>
    /// Gets the range of one upper assembly in whole map tiles.
    /// </summary>
    /// <param name="weapon">The represented upper assembly.</param>
    /// <returns>The range rounded down, as the threat map counts it.</returns>
    private static int GetRangeInTiles(PrototypeWeaponDefinition weapon) =>
        weapon.MaximumRangeInPixels / CombatDefinition.PixelsPerTile;

    /// <summary>
    /// Creates the name, support modules, and price text of one saved prototype design.
    /// </summary>
    /// <param name="design">The represented saved design.</param>
    /// <returns>The chassis and the weapon, each mounted support module, and the price.</returns>
    internal static string GetDesignText(PrototypeDesign design)
    {
        PrototypeConfiguration configuration = design.Configuration;
        string chassis = PrototypeModuleCatalog.Get(
            PrototypeModuleCatalog.GetChassisIndex(configuration.ChassisSize)).Name;
        string weapon = PrototypeModuleCatalog.Get(configuration.WeaponIndex).Name;
        string supportModules = string.Concat(
            configuration.GetSupportModules().Select(module => $" +{GameText.Get(module.Name)}"));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{GameText.Get(chassis)} / {GameText.Get(weapon)}{supportModules} {design.Cost}");
    }

    /// <summary>Explains the faction-specific prerequisite of the minimap.</summary>
    internal static string MinimapRequirement(GameSpriteFaction faction) =>
        GameText.Format("Minimap [Tab] - {0} level 1, enemy contacts at level 2",
            GameText.Get(GetBuildingName(faction, UpgradeEffectResolver.IsFactionWideWeaponsBuilding)));

    /// <summary>Lists the actions available on a product tile.</summary>
    internal static string ProductActions(bool building) => building
        ? GameText.Get("Left click to place | Right click to cancel\nAlt + click to show producer")
        : GameText.Get("Left click to queue | Right click to reduce\nCtrl + left for continuous production\nCtrl + right to cancel the order\nAlt + click to show producer");
}
