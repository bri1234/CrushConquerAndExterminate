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

using GameCoreLib.Numerics;

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Maps geometrically ordered direction slots to explicit sprite animations.
/// </summary>
public sealed class GameSpriteDirectionalAnimationBank
{
    /// <summary>
    /// Creates a directional animation bank.
    /// </summary>
    /// <param name="state">The state selecting the bank.</param>
    /// <param name="animationIndicesByDirection">The eight or sixteen nullable animation indices.</param>
    public GameSpriteDirectionalAnimationBank(
        GameSpriteDirectionalAnimationState state,
        IEnumerable<int?> animationIndicesByDirection)
    {
        ArgumentNullException.ThrowIfNull(animationIndicesByDirection);
        int?[] animationIndices = animationIndicesByDirection.ToArray();
        if (animationIndices.Length is not (8 or 16) ||
            animationIndices.Any(index => index < 0))
        {
            throw new ArgumentException(
                "A directional animation bank must contain eight or sixteen non-negative nullable indices.",
                nameof(animationIndicesByDirection));
        }

        State = state;
        AnimationIndicesByDirection = Array.AsReadOnly(animationIndices);
    }

    /// <summary>Gets the state selecting this bank.</summary>
    public GameSpriteDirectionalAnimationState State
    {
        get;
    }

    /// <summary>Gets the number of direction slots.</summary>
    public int DirectionCount => AnimationIndicesByDirection.Count;

    /// <summary>Gets the animation indices ordered clockwise from north.</summary>
    public IReadOnlyList<int?> AnimationIndicesByDirection
    {
        get;
    }

    /// <summary>
    /// Gets the optional animation selected by an eight-bit clockwise angle.
    /// </summary>
    /// <param name="angle">The angle where zero is north and 64 is east.</param>
    /// <returns>The selected animation index, or <see langword="null"/> for an unavailable slot.</returns>
    public int? GetAnimationIndex(byte angle)
    {
        int slot = DirectionCount == 8
            ? KkndDirectionAngle.ToEightDirection(angle)
            : KkndDirectionAngle.ToSixteenDirection(angle);
        return AnimationIndicesByDirection[slot];
    }
}
