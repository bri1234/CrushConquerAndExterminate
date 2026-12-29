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

using System.Text.Json;
using System.Text.Json.Serialization;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Combat;

/// <summary>
/// Reads and writes the editable combat balance as a JSON file.
/// </summary>
public static class CombatBalanceFile
{
    /// <summary>The file name the game looks for in its settings directory.</summary>
    public const string FileName = "combat-balance.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    /// <summary>Reads a balance file and applies its values to the default ones.</summary>
    /// <param name="path">The JSON file.</param>
    /// <returns>The balance the file describes.</returns>
    /// <exception cref="InvalidDataException">The file is malformed or contains an invalid value.</exception>
    public static CombatBalance Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadAllText(path));
    }

    /// <summary>
    /// Writes every value of a balance as a complete JSON file.
    /// </summary>
    /// <param name="path">The JSON file to create or replace.</param>
    /// <param name="balance">The balance to write.</param>
    public static void Save(string path, CombatBalance balance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        File.WriteAllText(path, Format(balance));
    }

    /// <summary>Reads balance values from JSON text and applies them to the default ones.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The balance the text describes.</returns>
    /// <exception cref="InvalidDataException">The text is malformed or contains an invalid value.</exception>
    public static CombatBalance Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        BalanceDocument document;
        try
        {
            document = JsonSerializer.Deserialize<BalanceDocument>(json, JsonOptions)
                ?? throw new InvalidDataException("The combat balance file is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The combat balance file is not valid JSON: {exception.Message}", exception);
        }

        CombatBalance balance = CombatBalance.Default;
        balance = ApplyDefinitions(balance, document.Definitions ?? []);
        return ApplyWeapons(balance, document.Weapons ?? []);
    }

    /// <summary>
    /// Writes every value of a balance as JSON text, with names that help to edit it.
    /// </summary>
    /// <param name="balance">The balance to write.</param>
    /// <returns>The JSON text.</returns>
    public static string Format(CombatBalance balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        var document = new BalanceDocument
        {
            Definitions = CombatDefinitionCatalog.All
                .Where(definition => GetDefinitionName(definition.DefinitionId) is not null)
                .Select(definition => new DefinitionEntry
                {
                    Id = definition.DefinitionId,
                    Name = GetDefinitionName(definition.DefinitionId),
                    DamageClass = FormatDamageClass(definition.TargetClass),
                    Armor = balance.GetBaseArmor(definition.DefinitionId),
                })
                .ToList(),
            Weapons = WeaponCatalog.All
                .Select(weapon => new WeaponEntry
                {
                    Id = weapon.WeaponId,
                    UsedBy = GetWeaponUsers(weapon.WeaponId),
                    Damage = Enum.GetValues<DamageClass>().ToDictionary(
                        FormatDamageClass,
                        damageClass => balance.GetBaseDamage(weapon.WeaponId, damageClass)),
                })
                .ToList(),
        };
        return JsonSerializer.Serialize(document, JsonOptions);
    }

    /// <summary>Applies the armour of every listed definition.</summary>
    private static CombatBalance ApplyDefinitions(CombatBalance balance, List<DefinitionEntry> entries)
    {
        var seen = new HashSet<int>();
        foreach (DefinitionEntry entry in entries)
        {
            if (!CombatDefinitionCatalog.TryGet(entry.Id, out CombatDefinition? definition))
            {
                throw new InvalidDataException($"Definition {entry.Id} does not exist.");
            }

            if (!seen.Add(entry.Id))
            {
                throw new InvalidDataException($"Definition {entry.Id} is listed twice.");
            }

            if (entry.DamageClass is not null && entry.DamageClass != FormatDamageClass(definition.TargetClass))
            {
                throw new InvalidDataException(
                    $"Definition {entry.Id} has the damage class '{FormatDamageClass(definition.TargetClass)}', " +
                    "which cannot be changed.");
            }

            if (entry.Armor is not int armor)
            {
                continue;
            }

            if ((uint)armor > CombatBalance.MaximumArmor)
            {
                throw new InvalidDataException(
                    $"The armor {armor} of definition {entry.Id} is outside 0 to {CombatBalance.MaximumArmor}.");
            }

            balance = balance.WithBaseArmor(entry.Id, armor);
        }

        return balance;
    }

    /// <summary>Applies the damage of every listed weapon.</summary>
    private static CombatBalance ApplyWeapons(CombatBalance balance, List<WeaponEntry> entries)
    {
        var seen = new HashSet<int>();
        foreach (WeaponEntry entry in entries)
        {
            if (!WeaponCatalog.TryGet(entry.Id, out _))
            {
                throw new InvalidDataException($"Weapon {entry.Id} does not exist.");
            }

            if (!seen.Add(entry.Id))
            {
                throw new InvalidDataException($"Weapon {entry.Id} is listed twice.");
            }

            foreach ((string className, int damage) in entry.Damage ?? [])
            {
                if (!TryParseDamageClass(className, out DamageClass damageClass))
                {
                    throw new InvalidDataException(
                        $"Weapon {entry.Id} names the unknown damage class '{className}'.");
                }

                if ((uint)damage > CombatBalance.MaximumDamage)
                {
                    throw new InvalidDataException(
                        $"The damage {damage} of weapon {entry.Id} against '{className}' is outside 0 to " +
                        $"{CombatBalance.MaximumDamage}.");
                }

                balance = balance.WithBaseDamage(entry.Id, damageClass, damage);
            }
        }

        return balance;
    }

    /// <summary>Gets the display name of a producible definition, or null for any other one.</summary>
    private static string? GetDefinitionName(int definitionId) =>
        ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? definition)
            ? definition.DisplayName
            : null;

    /// <summary>Lists the named definitions and prototype weapons that fire one weapon.</summary>
    private static List<string> GetWeaponUsers(int weaponId)
    {
        List<string> users = CombatDefinitionCatalog.All
            .Where(definition => definition.WeaponIds.Contains(weaponId))
            .Select(definition => GetDefinitionName(definition.DefinitionId))
            .OfType<string>()
            .Distinct()
            .ToList();
        users.AddRange(PrototypeWeaponCatalog.All
            .Where(weapon => weapon.WeaponId == weaponId)
            .Select(weapon => $"prototype weapon {weapon.WeaponIndex}"));
        return users;
    }

    /// <summary>Gets the name of a damage class as the file writes it.</summary>
    private static string FormatDamageClass(DamageClass damageClass) =>
        JsonNamingPolicy.CamelCase.ConvertName(damageClass.ToString());

    /// <summary>Reads the name of a damage class as the file writes it.</summary>
    private static bool TryParseDamageClass(string name, out DamageClass damageClass)
    {
        foreach (DamageClass candidate in Enum.GetValues<DamageClass>())
        {
            if (FormatDamageClass(candidate) == name)
            {
                damageClass = candidate;
                return true;
            }
        }

        damageClass = default;
        return false;
    }

    /// <summary>The root of the balance file.</summary>
    private sealed class BalanceDocument
    {
        /// <summary>Gets or sets the definitions whose armour the file sets.</summary>
        public List<DefinitionEntry>? Definitions { get; set; }

        /// <summary>Gets or sets the weapons whose damage the file sets.</summary>
        public List<WeaponEntry>? Weapons { get; set; }
    }

    /// <summary>The armour of one definition.</summary>
    private sealed class DefinitionEntry
    {
        /// <summary>Gets or sets the entity-definition identifier.</summary>
        public int Id { get; set; }

        /// <summary>Gets or sets the display name, which only helps a reader.</summary>
        public string? Name { get; set; }

        /// <summary>Gets or sets the damage class, which must match the game when it is given.</summary>
        public string? DamageClass { get; set; }

        /// <summary>Gets or sets base armour in fractions of 256, or null to keep the default.</summary>
        public int? Armor { get; set; }
    }

    /// <summary>The damage of one weapon.</summary>
    private sealed class WeaponEntry
    {
        /// <summary>Gets or sets the weapon identifier.</summary>
        public int Id { get; set; }

        /// <summary>Gets or sets the definitions that fire the weapon, which only helps a reader.</summary>
        public List<string>? UsedBy { get; set; }

        /// <summary>Gets or sets damage by class. Omitted classes keep their default damage.</summary>
        public Dictionary<string, int>? Damage { get; set; }
    }
}
