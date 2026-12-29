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

namespace GameCoreLib.Combat;

/// <summary>
/// Holds the editable combat values of one match: the base armour of every definition and the
/// base damage every weapon deals to each damage class.
/// </summary>
public sealed class CombatBalance : IEquatable<CombatBalance>
{
    /// <summary>Maximum base armor stored in a byte.</summary>
    public const int MaximumArmor = 255;

    /// <summary>Maximum permitted base damage.</summary>
    public const int MaximumDamage = 4000;

    /// <summary>The number of damage classes every weapon carries a value for.</summary>
    private static readonly int DamageClassCount = Enum.GetValues<DamageClass>().Length;

    private readonly int[] _baseArmor;
    private readonly int[] _baseDamage;
    private readonly int _hashCode;

    /// <summary>Gets the default armor and damage values.</summary>
    public static CombatBalance Default { get; } = CreateDefault();

    /// <summary>Gets the number of entity definitions the balance covers.</summary>
    public int DefinitionCount => _baseArmor.Length;

    /// <summary>Gets the number of weapons the balance covers.</summary>
    public int WeaponCount => _baseDamage.Length / DamageClassCount;

    /// <summary>Gets whether all values match the defaults.</summary>
    public bool IsDefault => Equals(Default);

    /// <summary>Creates a validated balance from complete value tables.</summary>
    /// <param name="baseArmor">The base armour of every definition, indexed by definition identifier.</param>
    /// <param name="baseDamage">
    /// The base damage of every weapon, indexed by weapon identifier times the number of damage classes
    /// plus the damage class.
    /// </param>
    private CombatBalance(int[] baseArmor, int[] baseDamage)
    {
        if (baseDamage.Length % DamageClassCount != 0)
        {
            throw new ArgumentException("Every weapon needs one damage value per damage class.", nameof(baseDamage));
        }

        foreach (int armor in baseArmor)
        {
            ValidateArmor(armor);
        }

        foreach (int damage in baseDamage)
        {
            ValidateDamage(damage);
        }

        _baseArmor = baseArmor;
        _baseDamage = baseDamage;
        _hashCode = ComputeHashCode(baseArmor, baseDamage);
    }

    /// <summary>
    /// Gets the base armour of one definition in fractions of 256.
    /// </summary>
    /// <param name="definitionId">The entity-definition identifier; a prototype uses its chassis.</param>
    /// <returns>The base armour from zero through <see cref="MaximumArmor"/>.</returns>
    public int GetBaseArmor(int definitionId)
    {
        ValidateDefinitionId(definitionId);
        return _baseArmor[definitionId];
    }

    /// <summary>
    /// Gets the base damage reduction of one definition in percent.
    /// </summary>
    /// <param name="definitionId">The entity-definition identifier; a prototype uses its chassis.</param>
    /// <returns>The reduction from zero through one hundred.</returns>
    public int GetArmorPercent(int definitionId) => VeterancyTables.ToPercent(GetBaseArmor(definitionId));

    /// <summary>
    /// Gets the base damage one weapon deals to one damage class, before armour and bonuses.
    /// </summary>
    /// <param name="weaponId">The weapon identifier.</param>
    /// <param name="damageClass">The damage class of the target that is hit.</param>
    /// <returns>The base damage from zero through <see cref="MaximumDamage"/>.</returns>
    public int GetBaseDamage(int weaponId, DamageClass damageClass)
    {
        ValidateWeaponId(weaponId);
        if (!Enum.IsDefined(damageClass))
        {
            throw new ArgumentOutOfRangeException(nameof(damageClass));
        }

        return _baseDamage[(weaponId * DamageClassCount) + (int)damageClass];
    }

    /// <summary>
    /// Creates a copy with the base armour of one definition replaced.
    /// </summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <param name="baseArmor">The new base armour in fractions of 256.</param>
    /// <returns>The changed balance.</returns>
    public CombatBalance WithBaseArmor(int definitionId, int baseArmor)
    {
        ValidateDefinitionId(definitionId);
        ValidateArmor(baseArmor);
        int[] armor = (int[])_baseArmor.Clone();
        armor[definitionId] = baseArmor;
        return new CombatBalance(armor, _baseDamage);
    }

    /// <summary>
    /// Creates a copy with the base damage of one weapon against one damage class replaced.
    /// </summary>
    /// <param name="weaponId">The weapon identifier.</param>
    /// <param name="damageClass">The damage class of the target.</param>
    /// <param name="baseDamage">The new base damage.</param>
    /// <returns>The changed balance.</returns>
    public CombatBalance WithBaseDamage(int weaponId, DamageClass damageClass, int baseDamage)
    {
        ValidateWeaponId(weaponId);
        ValidateDamage(baseDamage);
        if (!Enum.IsDefined(damageClass))
        {
            throw new ArgumentOutOfRangeException(nameof(damageClass));
        }

        int[] damage = (int[])_baseDamage.Clone();
        damage[(weaponId * DamageClassCount) + (int)damageClass] = baseDamage;
        return new CombatBalance(_baseArmor, damage);
    }

    /// <inheritdoc />
    public bool Equals(CombatBalance? other) =>
        other is not null &&
        (ReferenceEquals(this, other) ||
        (_hashCode == other._hashCode &&
        _baseArmor.AsSpan().SequenceEqual(other._baseArmor) &&
        _baseDamage.AsSpan().SequenceEqual(other._baseDamage)));

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as CombatBalance);

    /// <inheritdoc />
    /// <remarks>
    /// The computer players key their rating caches by balance, so the hash is computed once.
    /// </remarks>
    public override int GetHashCode() => _hashCode;

    /// <summary>
    /// Writes every value in a fixed order, for the game state snapshot.
    /// </summary>
    /// <param name="writer">The snapshot writer.</param>
    internal void Write(BinaryWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Write(_baseArmor.Length);
        foreach (int armor in _baseArmor)
        {
            writer.Write((byte)armor);
        }

        writer.Write(WeaponCount);
        foreach (int damage in _baseDamage)
        {
            writer.Write((short)damage);
        }
    }

    /// <summary>
    /// Reads the values <see cref="Write"/> stored.
    /// </summary>
    /// <param name="reader">The snapshot reader.</param>
    /// <returns>The restored balance.</returns>
    /// <exception cref="InvalidDataException">The stored tables do not fit the game.</exception>
    internal static CombatBalance Read(BinaryReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        int definitionCount = reader.ReadInt32();
        if (definitionCount != Default.DefinitionCount)
        {
            throw new InvalidDataException("The stored combat balance covers a different number of definitions.");
        }

        var armor = new int[definitionCount];
        for (int index = 0; index < armor.Length; index++)
        {
            armor[index] = reader.ReadByte();
        }

        int weaponCount = reader.ReadInt32();
        if (weaponCount != Default.WeaponCount)
        {
            throw new InvalidDataException("The stored combat balance covers a different number of weapons.");
        }

        var damage = new int[weaponCount * DamageClassCount];
        for (int index = 0; index < damage.Length; index++)
        {
            damage[index] = reader.ReadInt16();
        }

        CombatBalance balance;
        try
        {
            balance = new CombatBalance(armor, damage);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new InvalidDataException("The stored combat balance contains an invalid value.", exception);
        }

        // Most matches play the default values, and every restored state would otherwise add another copy of them to
        // the rating caches of the computer players.
        return balance.Equals(Default) ? Default : balance;
    }

    /// <summary>Creates the default balance from the combat tables.</summary>
    /// <returns>The default values.</returns>
    private static CombatBalance CreateDefault()
    {
        int[] armor = CombatDefinitionCatalog.All
            .Select(definition => definition.DefaultBaseArmor)
            .ToArray();
        int[] damage = WeaponCatalog.All
            .SelectMany(weapon => Enum.GetValues<DamageClass>().Select(weapon.GetDefaultBaseDamage))
            .ToArray();
        return new CombatBalance(armor, damage);
    }

    /// <summary>Combines every value into one hash code.</summary>
    private static int ComputeHashCode(int[] baseArmor, int[] baseDamage)
    {
        var hash = new HashCode();
        foreach (int value in baseArmor)
        {
            hash.Add(value);
        }

        foreach (int value in baseDamage)
        {
            hash.Add(value);
        }

        return hash.ToHashCode();
    }

    /// <summary>Rejects a definition identifier outside the balance.</summary>
    private void ValidateDefinitionId(int definitionId)
    {
        if ((uint)definitionId >= (uint)_baseArmor.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(definitionId));
        }
    }

    /// <summary>Rejects a weapon identifier outside the balance.</summary>
    private void ValidateWeaponId(int weaponId)
    {
        if ((uint)weaponId >= (uint)WeaponCount)
        {
            throw new ArgumentOutOfRangeException(nameof(weaponId));
        }
    }

    /// <summary>Rejects armor outside the supported range.</summary>
    private static void ValidateArmor(int armor) =>
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)armor, (uint)MaximumArmor, nameof(armor));

    /// <summary>Rejects damage outside the supported range.</summary>
    private static void ValidateDamage(int damage) =>
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)damage, (uint)MaximumDamage, nameof(damage));
}
