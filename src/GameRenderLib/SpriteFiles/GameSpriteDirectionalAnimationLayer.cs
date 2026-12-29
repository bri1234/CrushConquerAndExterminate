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

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Contains all state-dependent directional banks for one sprite layer.
/// </summary>
public sealed class GameSpriteDirectionalAnimationLayer
{
    private readonly IReadOnlyDictionary<GameSpriteDirectionalAnimationState, GameSpriteDirectionalAnimationBank>
        _banksByState;

    /// <summary>
    /// Creates a directional sprite layer.
    /// </summary>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    /// <param name="banks">The unique state-dependent banks.</param>
    public GameSpriteDirectionalAnimationLayer(
        int spriteId,
        IEnumerable<GameSpriteDirectionalAnimationBank> banks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
        ArgumentNullException.ThrowIfNull(banks);
        GameSpriteDirectionalAnimationBank[] bankArray = banks.ToArray();
        if (bankArray.Select(bank => bank.State).Distinct().Count() != bankArray.Length)
        {
            throw new ArgumentException("A directional layer must contain unique animation states.", nameof(banks));
        }

        SpriteId = spriteId;
        Banks = Array.AsReadOnly(bankArray);
        _banksByState = bankArray.ToDictionary(bank => bank.State);
    }

    /// <summary>Gets the stable CCS sprite identifier.</summary>
    public int SpriteId
    {
        get;
    }

    /// <summary>Gets the directional banks.</summary>
    public IReadOnlyList<GameSpriteDirectionalAnimationBank> Banks
    {
        get;
    }

    /// <summary>
    /// Gets a directional bank by state.
    /// </summary>
    /// <param name="state">The state to find.</param>
    /// <returns>The matching bank.</returns>
    public GameSpriteDirectionalAnimationBank GetBank(GameSpriteDirectionalAnimationState state) =>
        _banksByState[state];

    /// <summary>
    /// Tries to get a directional bank by state.
    /// </summary>
    /// <param name="state">The state to find.</param>
    /// <param name="bank">Receives the matching bank.</param>
    /// <returns><see langword="true"/> when the state exists.</returns>
    public bool TryGetBank(
        GameSpriteDirectionalAnimationState state,
        out GameSpriteDirectionalAnimationBank? bank) =>
        _banksByState.TryGetValue(state, out bank);
}
