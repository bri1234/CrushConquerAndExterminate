/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Stores the explored and currently visible map tiles of one player as compact bit fields.
/// </summary>
public sealed class PlayerVisibilityMap
{
    private readonly ulong[] _exploredWords;
    private readonly ulong[] _visibleWords;

    /// <summary>Gets the player whose map knowledge is stored.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the map width in tiles.</summary>
    public int WidthInTiles
    {
        get;
    }

    /// <summary>Gets the map height in tiles.</summary>
    public int HeightInTiles
    {
        get;
    }

    /// <summary>Gets the canonical explored-field words for snapshot serialization.</summary>
    internal ReadOnlySpan<ulong> ExploredWords => _exploredWords;

    /// <summary>
    /// Creates an empty visibility map for one player.
    /// </summary>
    /// <param name="playerId">The positive player identifier.</param>
    /// <param name="widthInTiles">The positive map width.</param>
    /// <param name="heightInTiles">The positive map height.</param>
    internal PlayerVisibilityMap(int playerId, int widthInTiles, int heightInTiles)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(widthInTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(heightInTiles);
        int tileCount = checked(widthInTiles * heightInTiles);
        int wordCount = checked((tileCount + 63) / 64);
        PlayerId = playerId;
        WidthInTiles = widthInTiles;
        HeightInTiles = heightInTiles;
        _exploredWords = new ulong[wordCount];
        _visibleWords = new ulong[wordCount];
    }

    /// <summary>
    /// Gets the visibility state of one tile.
    /// </summary>
    /// <param name="column">The zero-based tile column.</param>
    /// <param name="row">The zero-based tile row.</param>
    /// <returns>The tile's current visibility state.</returns>
    public FogOfWarTileState GetTileState(int column, int row)
    {
        int index = GetTileIndex(column, row);
        if (index < 0)
        {
            return FogOfWarTileState.Unexplored;
        }

        ulong mask = 1UL << (index & 63);
        if ((_visibleWords[index >> 6] & mask) != 0)
        {
            return FogOfWarTileState.Visible;
        }

        return (_exploredWords[index >> 6] & mask) != 0
            ? FogOfWarTileState.Explored
            : FogOfWarTileState.Unexplored;
    }

    /// <summary>Clears the transient current-visibility field before rebuilding it.</summary>
    internal void ClearVisible() => Array.Clear(_visibleWords);

    /// <summary>
    /// Marks one in-bounds tile as currently visible.
    /// </summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    internal void Reveal(int column, int row)
    {
        int index = GetTileIndex(column, row);
        if (index >= 0)
        {
            _visibleWords[index >> 6] |= 1UL << (index & 63);
        }
    }

    /// <summary>Retains every currently visible tile as explored map knowledge.</summary>
    internal void CommitExploration()
    {
        for (int index = 0; index < _exploredWords.Length; index++)
        {
            _exploredWords[index] |= _visibleWords[index];
        }
    }

    /// <summary>
    /// Restores the canonical explored bit field from a snapshot.
    /// </summary>
    /// <param name="words">The exact number of words required by the map dimensions.</param>
    internal void RestoreExplored(ReadOnlySpan<ulong> words)
    {
        if (words.Length != _exploredWords.Length || HasSetPaddingBits(words))
        {
            throw new InvalidDataException("The fog-of-war exploration field is invalid.");
        }

        words.CopyTo(_exploredWords);
    }

    /// <summary>
    /// Determines whether unused bits after the last map tile are set.
    /// </summary>
    /// <param name="words">The prospective explored bit field.</param>
    /// <returns>Whether the field contains data outside the map.</returns>
    private bool HasSetPaddingBits(ReadOnlySpan<ulong> words)
    {
        int usedBits = checked(WidthInTiles * HeightInTiles) & 63;
        if (usedBits == 0)
        {
            return false;
        }

        ulong usedMask = (1UL << usedBits) - 1;
        return (words[^1] & ~usedMask) != 0;
    }

    /// <summary>
    /// Converts a tile coordinate into its row-major bit index.
    /// </summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The bit index, or minus one outside the map.</returns>
    private int GetTileIndex(int column, int row) =>
        (uint)column < (uint)WidthInTiles && (uint)row < (uint)HeightInTiles
            ? checked(row * WidthInTiles + column)
            : -1;
}
