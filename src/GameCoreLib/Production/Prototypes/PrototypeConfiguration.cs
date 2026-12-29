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

namespace GameCoreLib.Production.Prototypes;

/// <summary>
/// Describes one complete modular-vehicle design as chassis, weapon, and support modules.
/// </summary>
public readonly record struct PrototypeConfiguration
{
    /// <summary>The bit that marks a product identifier as a modular prototype.</summary>
    public const int PrototypeMarker = 0x8000;

    /// <summary>The bits holding the weapon record index.</summary>
    public const int WeaponIndexBits = 0x003F;

    /// <summary>The bits holding the chassis size class.</summary>
    public const int ChassisSizeBits = 0x00C0;

    /// <summary>The bits holding the mounted support modules.</summary>
    public const int SupportModuleBits = 0x7C00;

    /// <summary>The shift of the chassis size class inside the configuration word.</summary>
    private const int ChassisSizeShift = 6;

    /// <summary>Gets the selected chassis size.</summary>
    public PrototypeChassisSize ChassisSize
    {
        get;
    }

    /// <summary>Gets the module-table index of the mounted weapon.</summary>
    public int WeaponIndex
    {
        get;
    }

    /// <summary>Gets the mounted support modules.</summary>
    public PrototypeSupportModules SupportModules
    {
        get;
    }

    /// <summary>
    /// Creates one validated prototype design.
    /// </summary>
    /// <param name="chassisSize">The selected chassis size.</param>
    /// <param name="weaponIndex">The module-table index of the mounted weapon.</param>
    /// <param name="supportModules">The mounted support modules.</param>
    public PrototypeConfiguration(
        PrototypeChassisSize chassisSize,
        int weaponIndex,
        PrototypeSupportModules supportModules = PrototypeSupportModules.None)
    {
        if (!Enum.IsDefined(chassisSize))
        {
            throw new ArgumentOutOfRangeException(nameof(chassisSize));
        }

        if (PrototypeModuleCatalog.Get(weaponIndex).Kind != PrototypeModuleKind.Weapon)
        {
            throw new ArgumentOutOfRangeException(nameof(weaponIndex));
        }

        if (((int)supportModules & ~SupportModuleBits) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(supportModules));
        }

        ChassisSize = chassisSize;
        WeaponIndex = weaponIndex;
        SupportModules = supportModules;
    }

    /// <summary>Gets the load capacity contributed by the chassis.</summary>
    public int LoadCapacity => PrototypeModuleCatalog
        .Get(PrototypeModuleCatalog.GetChassisIndex(ChassisSize))
        .Weight;

    /// <summary>Gets the combined weight of the weapon and all mounted support modules.</summary>
    public int UsedWeight =>
        PrototypeModuleCatalog.Get(WeaponIndex).Weight +
        GetSupportModules().Sum(module => module.Weight);

    /// <summary>Gets the load capacity still available for further modules.</summary>
    public int RemainingLoadCapacity => LoadCapacity - UsedWeight;

    /// <summary>Gets whether the design stays within the load capacity of its chassis.</summary>
    public bool IsWithinLoadCapacity => RemainingLoadCapacity >= 0;

    /// <summary>Gets the price the configurator charges for the design.</summary>
    public int TotalCost => Sum(module => module.Cost);

    /// <summary>Gets the production duration of the design in seconds.</summary>
    public int TotalProductionTimeSeconds => Sum(module => module.ProductionTimeSeconds);

    /// <summary>
    /// Restores one design from its configuration word.
    /// </summary>
    /// <param name="configurationWord">The 16-bit configuration word.</param>
    /// <returns>The design encoded by the word.</returns>
    public static PrototypeConfiguration FromConfigurationWord(ushort configurationWord)
    {
        if (!TryFromConfigurationWord(configurationWord, out PrototypeConfiguration configuration))
        {
            throw new ArgumentOutOfRangeException(
                nameof(configurationWord),
                $"0x{configurationWord:X4} is not a valid prototype configuration word.");
        }

        return configuration;
    }

    /// <summary>
    /// Tries to restore one design from its configuration word.
    /// </summary>
    /// <param name="configurationWord">The 16-bit configuration word.</param>
    /// <param name="configuration">Receives the decoded design.</param>
    /// <returns><see langword="true"/> when the word describes a valid design.</returns>
    public static bool TryFromConfigurationWord(
        ushort configurationWord,
        out PrototypeConfiguration configuration)
    {
        configuration = default;
        int weaponIndex = configurationWord & WeaponIndexBits;
        int size = (configurationWord & ChassisSizeBits) >> ChassisSizeShift;
        if ((configurationWord & PrototypeMarker) == 0 ||
            size >= PrototypeModuleCatalog.ChassisSizeCount ||
            weaponIndex >= PrototypeModuleCatalog.FirstSupportIndex)
        {
            return false;
        }

        configuration = new PrototypeConfiguration(
            (PrototypeChassisSize)size,
            weaponIndex,
            (PrototypeSupportModules)(configurationWord & SupportModuleBits));
        return true;
    }

    /// <summary>Condenses the design into the configuration word.</summary>
    /// <returns>The 16-bit word identifying the product and configuring the finished vehicle.</returns>
    public ushort ToConfigurationWord() => (ushort)(
        PrototypeMarker |
        (int)SupportModules |
        ((int)ChassisSize << ChassisSizeShift) |
        WeaponIndex);

    /// <summary>
    /// Determines whether one support module is mounted.
    /// </summary>
    /// <param name="module">The support module to look for.</param>
    /// <returns><see langword="true"/> when the module is part of the design.</returns>
    public bool HasSupportModule(PrototypeSupportModules module) =>
        module != PrototypeSupportModules.None && (SupportModules & module) == module;

    /// <summary>
    /// Determines whether one support module is mounted.
    /// </summary>
    /// <param name="moduleIndex">The module-table index of a support module.</param>
    /// <returns><see langword="true"/> when the module is part of the design.</returns>
    public bool HasSupportModule(int moduleIndex)
    {
        PrototypeModule module = PrototypeModuleCatalog.Get(moduleIndex);
        if (module.Kind != PrototypeModuleKind.Support)
        {
            throw new ArgumentOutOfRangeException(nameof(moduleIndex));
        }

        return HasSupportModule(module.SupportModule);
    }

    /// <summary>Gets the mounted support modules in the order the name builder appends them.</summary>
    /// <returns>The mounted support modules ordered by their table index.</returns>
    public IEnumerable<PrototypeModule> GetSupportModules()
    {
        for (int index = PrototypeModuleCatalog.FirstSupportIndex;
            index < PrototypeModuleCatalog.FirstChassisIndex;
            index++)
        {
            PrototypeModule module = PrototypeModuleCatalog.Get(index);
            if (HasSupportModule(module.SupportModule))
            {
                yield return module;
            }
        }
    }

    /// <summary>
    /// Determines whether another weapon still fits onto the chassis.
    /// </summary>
    /// <param name="weaponIndex">The module-table index of the candidate weapon.</param>
    /// <returns><see langword="true"/> when the exchange stays within the load capacity.</returns>
    public bool CanSelectWeapon(int weaponIndex)
    {
        PrototypeModule weapon = PrototypeModuleCatalog.Get(weaponIndex);
        if (weapon.Kind != PrototypeModuleKind.Weapon)
        {
            throw new ArgumentOutOfRangeException(nameof(weaponIndex));
        }

        return PrototypeModuleCatalog.Get(WeaponIndex).Weight - weapon.Weight +
            RemainingLoadCapacity >= 0;
    }

    /// <summary>
    /// Determines whether one more support module still fits onto the chassis.
    /// </summary>
    /// <param name="moduleIndex">The module-table index of the candidate support module.</param>
    /// <returns>
    /// <see langword="true"/> when the module fits into the remaining load capacity. A module that
    /// is already mounted always fits.
    /// </returns>
    public bool CanEnableSupportModule(int moduleIndex)
    {
        PrototypeModule module = PrototypeModuleCatalog.Get(moduleIndex);
        if (module.Kind != PrototypeModuleKind.Support)
        {
            throw new ArgumentOutOfRangeException(nameof(moduleIndex));
        }

        return HasSupportModule(moduleIndex) || RemainingLoadCapacity - module.Weight >= 0;
    }

    /// <summary>
    /// Creates the same design on another chassis.
    /// </summary>
    /// <param name="chassisSize">The new chassis size.</param>
    /// <returns>The design using the new chassis, which may exceed its load capacity.</returns>
    public PrototypeConfiguration WithChassis(PrototypeChassisSize chassisSize) =>
        new(chassisSize, WeaponIndex, SupportModules);

    /// <summary>
    /// Creates the same design with another weapon.
    /// </summary>
    /// <param name="weaponIndex">The module-table index of the new weapon.</param>
    /// <returns>The design using the new weapon.</returns>
    public PrototypeConfiguration WithWeapon(int weaponIndex) =>
        new(ChassisSize, weaponIndex, SupportModules);

    /// <summary>
    /// Creates the same design with one support module added or removed.
    /// </summary>
    /// <param name="moduleIndex">The module-table index of the support module.</param>
    /// <param name="isMounted">Whether the module is part of the new design.</param>
    /// <returns>The design with the changed support module.</returns>
    public PrototypeConfiguration WithSupportModule(int moduleIndex, bool isMounted)
    {
        PrototypeModule module = PrototypeModuleCatalog.Get(moduleIndex);
        if (module.Kind != PrototypeModuleKind.Support)
        {
            throw new ArgumentOutOfRangeException(nameof(moduleIndex));
        }

        return new PrototypeConfiguration(
            ChassisSize,
            WeaponIndex,
            isMounted
                ? SupportModules | module.SupportModule
                : SupportModules & ~module.SupportModule);
    }

    /// <summary>
    /// Sums one module value across the chassis, the weapon, and all support modules.
    /// </summary>
    /// <param name="selector">The summed module value.</param>
    /// <returns>The total of the selected value.</returns>
    private int Sum(Func<PrototypeModule, int> selector) =>
        selector(PrototypeModuleCatalog.Get(
            PrototypeModuleCatalog.GetChassisIndex(ChassisSize))) +
        selector(PrototypeModuleCatalog.Get(WeaponIndex)) +
        GetSupportModules().Sum(selector);
}
