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

namespace GameCoreLib.Audio;

/// <summary>
/// Holds the random sound pools one entity definition answers its player with.
/// </summary>
public sealed class UnitVoiceProfile
{
    private readonly int[] _selectionRookie;
    private readonly int[] _selectionVeteran;
    private readonly int[] _orderRookie;
    private readonly int[] _orderVeteran;
    private readonly int[] _entityOrderRookie;
    private readonly int[] _entityOrderVeteran;

    /// <summary>Gets the stable entity-definition identifier.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>
    /// Creates one validated voice profile.
    /// </summary>
    /// <param name="definitionId">The stable entity-definition identifier.</param>
    /// <param name="selectionRookie">The sounds a fresh unit answers a selection with.</param>
    /// <param name="selectionVeteran">The sounds a veteran answers a selection with.</param>
    /// <param name="orderRookie">The sounds a fresh unit acknowledges an order with.</param>
    /// <param name="orderVeteran">The sounds a veteran acknowledges an order with.</param>
    /// <param name="entityOrderRookie">The sounds a fresh unit answers an object order with.</param>
    /// <param name="entityOrderVeteran">The sounds a veteran answers an object order with.</param>
    internal UnitVoiceProfile(
        int definitionId,
        int[] selectionRookie,
        int[] selectionVeteran,
        int[] orderRookie,
        int[] orderVeteran,
        int[] entityOrderRookie,
        int[] entityOrderVeteran)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        DefinitionId = definitionId;
        _selectionRookie = Validate(selectionRookie);
        _selectionVeteran = Validate(selectionVeteran);
        _orderRookie = Validate(orderRookie);
        _orderVeteran = Validate(orderVeteran);
        _entityOrderRookie = Validate(entityOrderRookie);
        _entityOrderVeteran = Validate(entityOrderVeteran);
    }

    /// <summary>
    /// Gets the pool one occasion draws from.
    /// </summary>
    /// <param name="kind">The occasion the unit answers.</param>
    /// <param name="veteranRank">The highest veteran rank taking part.</param>
    /// <returns>The sounds to draw from, empty when the unit stays silent.</returns>
    public IReadOnlyList<int> GetSounds(UnitVoiceKind kind, int veteranRank)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(veteranRank);
        bool isVeteran = veteranRank > 0;
        return kind switch
        {
            UnitVoiceKind.Selected => isVeteran ? _selectionVeteran : _selectionRookie,
            UnitVoiceKind.Ordered => isVeteran ? _orderVeteran : _orderRookie,
            UnitVoiceKind.OrderedToEntity =>
                isVeteran ? _entityOrderVeteran : _entityOrderRookie,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    /// <summary>
    /// Rejects a pool containing an impossible sound slot.
    /// </summary>
    /// <param name="sounds">The pool to validate.</param>
    /// <returns>The validated pool.</returns>
    private static int[] Validate(int[] sounds)
    {
        ArgumentNullException.ThrowIfNull(sounds);
        if (Array.Exists(sounds, sound => sound < 0))
        {
            throw new ArgumentException("A voice pool cannot contain a negative slot.", nameof(sounds));
        }

        return sounds;
    }
}
