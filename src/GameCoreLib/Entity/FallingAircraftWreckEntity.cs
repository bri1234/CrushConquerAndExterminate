/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Entity;

/// <summary>
/// Represents a destroyed aircraft falling before its crash blast is applied.
/// </summary>
public sealed class FallingAircraftWreckEntity : GameEntity
{
    /// <summary>The fallback vertical distance lost per simulation tick.</summary>
    public const int DefaultFallSpeedInPixelsPerTick = 8;

    /// <summary>The number of ticks the crash keeps producing its visible aftermath.</summary>
    public const int AftermathDurationTicks = 20;

    /// <summary>Gets the identifier of the destroyed aircraft.</summary>
    public Guid SourceEntityId
    {
        get;
    }

    /// <summary>Gets the source aircraft definition used to resolve its flight animation.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>Gets the retained clockwise aircraft body angle.</summary>
    public byte BodyAngle
    {
        get;
    }

    /// <summary>Gets the current non-negative height in pixels.</summary>
    public int HeightInPixels
    {
        get; private set;
    }

    /// <summary>Gets the positive vertical distance lost per simulation tick.</summary>
    public int FallSpeedInPixelsPerTick
    {
        get;
    }

    /// <summary>Gets the retained horizontal velocity of a normal aircraft wreck.</summary>
    public FixedVector2 HorizontalVelocity
    {
        get;
    }

    /// <summary>Gets whether reaching the ground must apply the crash damage descriptor.</summary>
    public bool AppliesCrashDamage
    {
        get;
    }

    /// <summary>Gets whether this is the Orion X special crash path.</summary>
    public bool IsOrionX
    {
        get;
    }

    /// <summary>
    /// Gets the aftermath counter, or minus one while the wreck is still falling or awaiting impact.
    /// </summary>
    public int AftermathTicksRemaining { get; private set; } = -1;

    /// <summary>Gets the next deterministic visible explosion sequence number.</summary>
    public uint ExplosionSequence
    {
        get; private set;
    }

    /// <summary>Gets whether the wreck has reached the ground.</summary>
    public bool HasLanded => HeightInPixels == 0;

    /// <summary>Gets whether the crash has entered its visible aftermath.</summary>
    public bool IsInAftermath => AftermathTicksRemaining >= 0;

    /// <summary>
    /// Creates a falling wreck retaining the aircraft's visible sprite state.
    /// </summary>
    /// <param name="position">The ground position below the wreck.</param>
    /// <param name="ownerId">The former aircraft owner.</param>
    /// <param name="spriteId">The aircraft sprite.</param>
    /// <param name="sourceEntityId">The destroyed aircraft identifier.</param>
    /// <param name="definitionId">The non-negative source aircraft definition.</param>
    /// <param name="bodyAngle">The retained clockwise body angle.</param>
    /// <param name="heightInPixels">The non-negative starting height.</param>
    /// <param name="appliesCrashDamage">Whether impact applies the aircraft crash weapon.</param>
    /// <param name="isOrionX">Whether the source is the Orion X.</param>
    /// <param name="fallSpeedInPixelsPerTick">The positive vertical fall speed.</param>
    /// <param name="horizontalVelocity">The retained horizontal velocity.</param>
    public FallingAircraftWreckEntity(
        FixedVector2 position,
        int ownerId,
        int spriteId,
        Guid sourceEntityId,
        int definitionId,
        byte bodyAngle,
        int heightInPixels,
        bool appliesCrashDamage = true,
        bool isOrionX = false,
        int fallSpeedInPixelsPerTick = DefaultFallSpeedInPixelsPerTick,
        FixedVector2? horizontalVelocity = null)
        : base(position, ownerId, spriteId)
    {
        if (sourceEntityId == Guid.Empty)
        {
            throw new ArgumentException("A falling wreck needs its source identifier.", nameof(sourceEntityId));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(heightInPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fallSpeedInPixelsPerTick);
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        SourceEntityId = sourceEntityId;
        DefinitionId = definitionId;
        BodyAngle = bodyAngle;
        HeightInPixels = heightInPixels;
        AppliesCrashDamage = appliesCrashDamage;
        IsOrionX = isOrionX;
        FallSpeedInPixelsPerTick = fallSpeedInPixelsPerTick;
        HorizontalVelocity = horizontalVelocity ?? FixedVector2.Zero;
    }

    /// <summary>Moves the wreck one tick toward the ground and along the map.</summary>
    /// <param name="mapWidthInPixels">The positive map width the wreck stays inside.</param>
    /// <param name="mapHeightInPixels">The positive map height the wreck stays inside.</param>
    /// <remarks>
    /// A wreck keeps the aircraft's horizontal velocity, so one shot down near an edge would
    /// otherwise drift off the map and detonate at a position no tile belongs to.
    /// </remarks>
    internal void AdvanceTick(int mapWidthInPixels, int mapHeightInPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mapWidthInPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mapHeightInPixels);
        Position = new FixedVector2(
            Clamp(Position.X + HorizontalVelocity.X, mapWidthInPixels),
            Clamp(Position.Y + HorizontalVelocity.Y, mapHeightInPixels));
        HeightInPixels = Math.Max(0, HeightInPixels - FallSpeedInPixelsPerTick);
    }

    /// <summary>Clamps one coordinate to the last position inside the map.</summary>
    private static Fixed64 Clamp(Fixed64 coordinate, int limitInPixels)
    {
        Fixed64 maximum = Fixed64.FromRaw(Fixed64.FromInt32(limitInPixels).RawValue - 1);
        return coordinate < Fixed64.Zero
            ? Fixed64.Zero
            : coordinate > maximum ? maximum : coordinate;
    }

    /// <summary>Starts the 20-through-zero explosion aftermath counter.</summary>
    internal void BeginAftermath()
    {
        if (!HasLanded || IsInAftermath)
        {
            throw new InvalidOperationException("Only a newly landed wreck can begin its aftermath.");
        }

        AftermathTicksRemaining = AftermathDurationTicks;
    }

    /// <summary>Consumes one aftermath tick after its optional explosion callback.</summary>
    internal void AdvanceAftermathTick()
    {
        if (!IsInAftermath)
        {
            throw new InvalidOperationException("The wreck has not begun its aftermath.");
        }

        AftermathTicksRemaining--;
    }

    /// <summary>Returns and advances the deterministic explosion child sequence.</summary>
    /// <returns>The next child sequence.</returns>
    internal uint NextExplosionSequence() => ExplosionSequence++;

    /// <summary>Restores the persisted crash aftermath state.</summary>
    /// <param name="aftermathTicksRemaining">Minus one or a value from zero through twenty.</param>
    /// <param name="explosionSequence">The next explosion child sequence.</param>
    internal void RestoreCrashState(int aftermathTicksRemaining, uint explosionSequence)
    {
        if (aftermathTicksRemaining < -1 || aftermathTicksRemaining > AftermathDurationTicks)
        {
            throw new ArgumentOutOfRangeException(nameof(aftermathTicksRemaining));
        }

        AftermathTicksRemaining = aftermathTicksRemaining;
        ExplosionSequence = explosionSequence;
    }
}
