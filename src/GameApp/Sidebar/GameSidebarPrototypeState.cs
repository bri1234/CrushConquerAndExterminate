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

using GameCoreLib.Production.Prototypes;

namespace GameApp.Sidebar;

/// <summary>
/// Holds the assembly the open prototype configurator currently shows.
/// </summary>
/// <remarks>
/// Only one configurator is open at a time. Opening another factory closes the previous one, and
/// the assembly restarts from the preselected chassis and weapon.
/// </remarks>
internal sealed class GameSidebarPrototypeState
{
    /// <summary>Gets the factory whose configurator is open, or <see langword="null"/>.</summary>
    internal Guid? OpenFactoryId
    {
        get; private set;
    }

    /// <summary>Gets the currently assembled design.</summary>
    internal PrototypeConfiguration Configuration
    {
        get; private set;
    }

    /// <summary>Gets whether a configurator is currently open.</summary>
    internal bool IsOpen => OpenFactoryId is not null;

    /// <summary>
    /// Opens the configurator of one factory with its preselected modules.
    /// </summary>
    /// <param name="factoryId">The vehicle factory owning the configurator.</param>
    /// <param name="chassisIndex">The preselected chassis.</param>
    /// <param name="weaponIndex">The preselected weapon.</param>
    internal void Open(Guid factoryId, int chassisIndex, int weaponIndex)
    {
        OpenFactoryId = factoryId;
        Configuration = new PrototypeConfiguration(
            PrototypeModuleCatalog.GetChassisSize(chassisIndex),
            weaponIndex);
    }

    /// <summary>
    /// Closes the open configurator and discards its assembly.
    /// </summary>
    internal void Close()
    {
        OpenFactoryId = null;
        Configuration = default;
    }

    /// <summary>
    /// Closes the configurator when its factory no longer offers one.
    /// </summary>
    /// <param name="columns">The currently available factory columns.</param>
    internal void CloseIfUnavailable(IReadOnlyList<GameSidebarPrototypeColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (OpenFactoryId is Guid factoryId &&
            !columns.Any(column => column.FactoryId == factoryId && column.IsConfiguratorAvailable))
        {
            Close();
        }
    }

    /// <summary>
    /// Mounts another chassis and drops what no longer fits onto it.
    /// </summary>
    /// <param name="chassisIndex">The newly selected chassis.</param>
    /// <param name="supportModules">The support modules in configurator order.</param>
    /// <param name="preselectedWeaponIndex">The weapon used as the last resort.</param>
    internal void SelectChassis(
        int chassisIndex,
        IReadOnlyList<int> supportModules,
        int preselectedWeaponIndex)
    {
        ArgumentNullException.ThrowIfNull(supportModules);
        Configuration = Configuration.WithChassis(
            PrototypeModuleCatalog.GetChassisSize(chassisIndex));
        for (int index = supportModules.Count - 1; index >= 0; index--)
        {
            if (Configuration.IsWithinLoadCapacity)
            {
                return;
            }

            int moduleIndex = supportModules[index];
            if (Configuration.HasSupportModule(moduleIndex))
            {
                Configuration = Configuration.WithSupportModule(moduleIndex, isMounted: false);
            }
        }

        if (!Configuration.IsWithinLoadCapacity)
        {
            Configuration = Configuration.WithWeapon(preselectedWeaponIndex);
        }
    }

    /// <summary>
    /// Mounts another weapon when it fits onto the current chassis.
    /// </summary>
    /// <param name="weaponIndex">The newly selected weapon.</param>
    /// <returns><see langword="true"/> when the weapon was mounted.</returns>
    internal bool SelectWeapon(int weaponIndex)
    {
        if (!Configuration.CanSelectWeapon(weaponIndex))
        {
            return false;
        }

        Configuration = Configuration.WithWeapon(weaponIndex);
        return true;
    }

    /// <summary>
    /// Mounts or removes one support module.
    /// </summary>
    /// <param name="moduleIndex">The toggled support module.</param>
    /// <returns><see langword="true"/> when the design changed.</returns>
    internal bool ToggleSupportModule(int moduleIndex)
    {
        if (Configuration.HasSupportModule(moduleIndex))
        {
            Configuration = Configuration.WithSupportModule(moduleIndex, isMounted: false);
            return true;
        }

        if (!Configuration.CanEnableSupportModule(moduleIndex))
        {
            return false;
        }

        Configuration = Configuration.WithSupportModule(moduleIndex, isMounted: true);
        return true;
    }
}
