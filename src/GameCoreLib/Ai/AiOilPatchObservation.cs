/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Ai;

/// <summary>
/// Captures one currently visible oil source without exposing the mutable source entity.
/// </summary>
public sealed class AiOilPatchObservation : IAiObservation
{
    /// <inheritdoc />
    public Guid Id
    {
        get;
    }

    /// <inheritdoc />
    public FixedVector2 Position
    {
        get;
    }

    /// <summary>Gets the remaining oil amount.</summary>
    public int OilContent
    {
        get;
    }

    /// <summary>Gets whether extraction leaves the amount unchanged.</summary>
    public bool IsOilUnlimited
    {
        get;
    }

    /// <summary>Gets whether an extractor occupies the source.</summary>
    public bool IsOccupied
    {
        get;
    }

    /// <summary>Gets whether the source is burning.</summary>
    public bool IsBurning
    {
        get;
    }

    /// <summary>Creates one immutable oil-source observation.</summary>
    /// <param name="id">The stable runtime identifier.</param>
    /// <param name="position">The source's world position.</param>
    /// <param name="oilContent">The remaining oil amount.</param>
    /// <param name="isOilUnlimited">Whether extraction leaves the amount unchanged.</param>
    /// <param name="isOccupied">Whether an extractor occupies the source.</param>
    /// <param name="isBurning">Whether the source is burning.</param>
    public AiOilPatchObservation(
        Guid id,
        FixedVector2 position,
        int oilContent,
        bool isOilUnlimited,
        bool isOccupied,
        bool isBurning)
    {
        Id = id;
        Position = position;
        OilContent = oilContent;
        IsOilUnlimited = isOilUnlimited;
        IsOccupied = isOccupied;
        IsBurning = isBurning;
    }
}
