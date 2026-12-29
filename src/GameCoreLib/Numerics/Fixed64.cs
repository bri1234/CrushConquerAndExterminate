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

namespace GameCoreLib.Numerics;

/// <summary>
/// Represents a deterministic signed 32.32 fixed-point number.
/// </summary>
public readonly struct Fixed64 : IComparable<Fixed64>, IEquatable<Fixed64>
{
    /// <summary>
    /// The number of fractional bits stored in the raw value.
    /// </summary>
    public const int FractionalBits = 32;

    /// <summary>
    /// The raw value representing one whole unit.
    /// </summary>
    public const long OneRaw = 1L << FractionalBits;

    /// <summary>
    /// Gets a fixed-point zero.
    /// </summary>
    public static Fixed64 Zero { get; } = new(0);

    /// <summary>
    /// Gets the signed 32.32 representation.
    /// </summary>
    public long RawValue
    {
        get;
    }

    /// <summary>
    /// Creates a fixed-point value from its raw representation.
    /// </summary>
    /// <param name="rawValue">The signed 32.32 representation.</param>
    private Fixed64(long rawValue)
    {
        RawValue = rawValue;
    }

    /// <summary>
    /// Creates a fixed-point number from its raw representation.
    /// </summary>
    /// <param name="rawValue">The signed 32.32 representation.</param>
    /// <returns>The corresponding fixed-point number.</returns>
    public static Fixed64 FromRaw(long rawValue) => new(rawValue);

    /// <summary>
    /// Creates a whole fixed-point number from a 32-bit integer.
    /// </summary>
    /// <param name="value">The whole-number value.</param>
    /// <returns>The corresponding fixed-point number.</returns>
    public static Fixed64 FromInt32(int value) => new((long)value << FractionalBits);

    /// <summary>
    /// Converts the value to a single-precision number for presentation only.
    /// </summary>
    /// <returns>The approximate floating-point value.</returns>
    public float ToSingle() => RawValue / (float)OneRaw;

    /// <summary>
    /// Compares this value with another fixed-point value.
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns>A signed comparison result.</returns>
    public int CompareTo(Fixed64 other) => RawValue.CompareTo(other.RawValue);

    /// <summary>
    /// Determines whether this value has the same raw representation as another value.
    /// </summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns><see langword="true"/> when both values are equal.</returns>
    public bool Equals(Fixed64 other) => RawValue == other.RawValue;

    /// <summary>
    /// Determines whether this value equals another object.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when the object is an equal fixed-point value.</returns>
    public override bool Equals(object? obj) => obj is Fixed64 other && Equals(other);

    /// <summary>
    /// Returns a hash code based on the raw fixed-point representation.
    /// </summary>
    /// <returns>The value hash code.</returns>
    public override int GetHashCode() => RawValue.GetHashCode();

    /// <summary>
    /// Returns an invariant human-readable representation.
    /// </summary>
    /// <returns>The approximate decimal value.</returns>
    public override string ToString() =>
        (RawValue / (double)OneRaw).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Adds two fixed-point values.
    /// </summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns>The checked sum.</returns>
    public static Fixed64 operator +(Fixed64 left, Fixed64 right) =>
        new(checked(left.RawValue + right.RawValue));

    /// <summary>
    /// Subtracts one fixed-point value from another.
    /// </summary>
    /// <param name="left">The value to subtract from.</param>
    /// <param name="right">The value to subtract.</param>
    /// <returns>The checked difference.</returns>
    public static Fixed64 operator -(Fixed64 left, Fixed64 right) =>
        new(checked(left.RawValue - right.RawValue));

    /// <summary>
    /// Determines whether two fixed-point values are equal.
    /// </summary>
    public static bool operator ==(Fixed64 left, Fixed64 right) => left.Equals(right);

    /// <summary>
    /// Determines whether two fixed-point values differ.
    /// </summary>
    public static bool operator !=(Fixed64 left, Fixed64 right) => !left.Equals(right);

    /// <summary>
    /// Determines whether the left value is less than the right value.
    /// </summary>
    public static bool operator <(Fixed64 left, Fixed64 right) => left.RawValue < right.RawValue;

    /// <summary>
    /// Determines whether the left value is greater than the right value.
    /// </summary>
    public static bool operator >(Fixed64 left, Fixed64 right) => left.RawValue > right.RawValue;

    /// <summary>
    /// Determines whether the left value is less than or equal to the right value.
    /// </summary>
    public static bool operator <=(Fixed64 left, Fixed64 right) => left.RawValue <= right.RawValue;

    /// <summary>
    /// Determines whether the left value is greater than or equal to the right value.
    /// </summary>
    public static bool operator >=(Fixed64 left, Fixed64 right) => left.RawValue >= right.RawValue;
}
