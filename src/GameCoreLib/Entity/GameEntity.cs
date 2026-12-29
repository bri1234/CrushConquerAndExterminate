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

using GameCoreLib.Combat;

namespace GameCoreLib.Entity;

/// <summary>
/// Provides the common runtime state of an entity in the game world.
/// </summary>
public abstract class GameEntity
{
    /// <summary>
    /// Gets the unique runtime identifier of the entity.
    /// </summary>
    public Guid Id
    {
        get; private set;
    }

    /// <summary>
    /// Gets or sets the entity position in world pixels.
    /// </summary>
    public FixedVector2 Position
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the identifier of the owning player.
    /// </summary>
    public int OwnerId
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the stable CCS sprite identifier used to draw the entity.
    /// </summary>
    public int SpriteId
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the animation identifier selected when no direction table is active.
    /// </summary>
    public int AnimationIndex
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets a raw MOBD sequence selector, or minus one to use <see cref="AnimationIndex"/>.
    /// </summary>
    public int RawAnimationSelector { get; set; } = -1;

    /// <summary>
    /// Gets or sets the direction-table identifier, or minus one to use <see cref="AnimationIndex"/> directly.
    /// </summary>
    public int DirectionTableIndex { get; set; } = -1;

    /// <summary>
    /// Gets or sets the zero-based direction passed to the active direction table.
    /// </summary>
    public int Direction
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the zero-based frame selected from the resolved animation.
    /// </summary>
    public int FrameIndex
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the optional independent visual state of a permanently attached secondary sprite.
    /// </summary>
    public SecondarySpriteState? SecondarySprite
    {
        get; set;
    }

    /// <summary>
    /// Gets the state of this entity's deterministic random stream.
    /// </summary>
    /// <remarks>
    /// Every entity draws its random numbers from its own stream instead of from one global
    /// generator, so that combat outcomes do not depend on the order in which systems
    /// iterate. <see cref="GameMap"/> seeds the stream from the match seed and the entity
    /// identifier when the entity is added; zero means it has not been seeded yet.
    /// </remarks>
    public uint RandomState
    {
        get; internal set;
    }

    /// <summary>
    /// Draws a value uniformly distributed over a half-open range starting at zero.
    /// </summary>
    /// <param name="bound">The positive exclusive upper bound.</param>
    /// <returns>A value from zero through <paramref name="bound"/> minus one.</returns>
    internal int NextRandomBelow(int bound)
    {
        DeterministicRandom random = OpenRandom();
        int value = random.NextBelow(bound);
        RandomState = random.State;
        return value;
    }

    /// <summary>
    /// Draws a value uniformly distributed over a range centred on zero.
    /// </summary>
    /// <param name="magnitude">The non-negative largest absolute value.</param>
    /// <returns>A value from minus <paramref name="magnitude"/> through it.</returns>
    internal int NextRandomSigned(int magnitude)
    {
        DeterministicRandom random = OpenRandom();
        int value = random.NextSigned(magnitude);
        RandomState = random.State;
        return value;
    }

    /// <summary>
    /// Decides one event with a given chance in percent.
    /// </summary>
    /// <param name="chancePercent">The chance from zero through one hundred.</param>
    /// <returns>Whether the event occurs.</returns>
    internal bool NextRandomChance(int chancePercent)
    {
        DeterministicRandom random = OpenRandom();
        bool occurred = random.NextChance(chancePercent);
        RandomState = random.State;
        return occurred;
    }

    /// <summary>
    /// Draws one raw state word from the stream.
    /// </summary>
    /// <returns>The next state word, suitable as the seed of a derived stream.</returns>
    internal uint NextRandomSeed()
    {
        DeterministicRandom random = OpenRandom();
        uint value = random.Next();
        RandomState = random.State;
        return value;
    }

    /// <summary>
    /// Opens the random stream of this entity, rejecting an unseeded one.
    /// </summary>
    /// <returns>The generator continuing this entity's stream.</returns>
    private DeterministicRandom OpenRandom()
    {
        if (RandomState == 0)
        {
            throw new InvalidOperationException(
                $"Entity {Id} has no random stream because it was never added to a map.");
        }

        return new DeterministicRandom(RandomState);
    }

    /// <summary>
    /// Initializes the common runtime state of an entity.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    protected GameEntity(FixedVector2 position, int ownerId, int spriteId)
        : this(position, ownerId, spriteId, Guid.NewGuid())
    {
    }

    /// <summary>Initializes common runtime state with an explicitly stable identifier.</summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    /// <param name="id">The non-empty runtime identifier.</param>
    protected GameEntity(FixedVector2 position, int ownerId, int spriteId, Guid id)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
        if (id == Guid.Empty)
        {
            throw new ArgumentException("The entity identifier must not be empty.", nameof(id));
        }

        Id = id;
        Position = position;
        OwnerId = ownerId;
        SpriteId = spriteId;
    }

    /// <summary>
    /// Restores the identity read from a persisted level.
    /// </summary>
    /// <param name="id">The persisted non-empty entity identifier.</param>
    internal void RestorePersistentState(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("The entity identifier must not be empty.", nameof(id));
        }

        Id = id;
    }

    /// <summary>
    /// Restores the random stream read from a persisted level.
    /// </summary>
    /// <param name="randomState">The persisted stream state, where zero means unseeded.</param>
    internal void RestoreRandomState(uint randomState) => RandomState = randomState;
}
