using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Render;

/// <summary>Resolves legacy frame data for offline sprite measurements and archive diagnostics.</summary>
internal static class LegacyFrameSelection
{
    private const int TechBunkerOpeningAnimationIndex = 1;

    /// <summary>
    /// Resolves a frame from direct or direction-dependent visual state.
    /// </summary>
    /// <remarks>Projectiles play MOBD animations from their elapsed flight ticks, including after turns.</remarks>
    /// <param name="sprite">The entity sprite.</param>
    /// <param name="animationIndex">The directly selected animation identifier.</param>
    /// <param name="directionTableIndex">The direction-table identifier, or minus one.</param>
    /// <param name="direction">The selected direction.</param>
    /// <param name="frameIndex">The selected frame index.</param>
    /// <param name="entity">The entity used for validation diagnostics.</param>
    /// <param name="role">The sprite role used for diagnostics.</param>
    /// <param name="animationElapsedTime">
    /// The optional elapsed time used to resolve a visual frame.
    /// </param>
    /// <param name="useMobdTiming">Whether MOBD timing advances this layer visually.</param>
    /// <param name="staggerLoopPhase">
    /// Whether a looping animation starts at this entity's own phase instead of at its first
    /// frame, so that identical units do not run in lockstep off the shared clock.
    /// </param>
    /// <returns>The resolved frame.</returns>
    internal static GameSpriteFrame GetFrame(
        GameSprite sprite,
        int animationIndex,
        int directionTableIndex,
        int direction,
        int frameIndex,
        GameEntity entity,
        string role,
        TimeSpan? animationElapsedTime = null,
        bool useMobdTiming = false,
        bool staggerLoopPhase = false)
    {
        if (entity is Projectile projectile)
        {
            animationElapsedTime = TimeSpan.FromTicks(
                (long)projectile.ElapsedTicks * TimeSpan.TicksPerSecond / GameRules.TicksPerSecond);
            useMobdTiming = true;
        }

        int rawStartFrameIndex = 0;
        GameSpriteAnimation? rawAnimation = null;
        if (entity.RawAnimationSelector >= 0)
        {
            (rawAnimation, rawStartFrameIndex) = GameSpriteSequenceResolver.Resolve(
                sprite,
                entity.RawAnimationSelector);
            animationIndex = rawAnimation.Index;
            frameIndex = checked(frameIndex + rawStartFrameIndex);
            directionTableIndex = -1;
        }

        if (directionTableIndex >= 0)
        {
            GameSpriteDirectionTable directionTable = sprite.DirectionTables.FirstOrDefault(
                    table => table.Index == directionTableIndex)
                ?? throw new InvalidOperationException(
                    $"Entity {entity.Id} references missing {role} direction table " +
                    $"{directionTableIndex} of sprite {sprite.Id}.");

            try
            {
                animationIndex = directionTable.GetAnimationIndex(direction);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                throw new InvalidOperationException(
                    $"Entity {entity.Id} selects invalid {role} direction {direction} for direction table " +
                    $"{directionTable.Index} of sprite {sprite.Id}.",
                    exception);
            }
        }

        GameSpriteAnimation animation = rawAnimation ?? sprite.Animations.FirstOrDefault(
                candidate => candidate.Index == animationIndex)
            ?? throw new InvalidOperationException(
                $"Entity {entity.Id} references missing {role} animation {animationIndex} " +
                $"of sprite {sprite.Id}.");
        // Fire frames are simulation state, including mount overrides and combat clock substeps. A visual clock must
        // never advance this layer independently of its muzzle events.
        if (entity is DamageableEntity { IsFiring: true } firing &&
            GameCoreLib.Combat.CombatLoadoutResolver.TryResolve(firing, out var firingDefinition) &&
            firingDefinition.WeaponIds.Count > 0 &&
            ((role == "secondary" && entity.SecondarySprite is not null) ||
             (role == "primary" && entity.SecondarySprite is null)))
        {
            frameIndex = Math.Min(GameCoreLib.Combat.MuzzleCatalog.GetFiringFrameIndex(firing), animation.Frames.Count - 1);
            animationElapsedTime = null;
        }
        if (animationElapsedTime is TimeSpan elapsedTime)
        {
            // The phase belongs to the playback: without a clock the first frame stays the
            // first frame, so a still preview keeps showing the same image it always did.
            if (staggerLoopPhase)
            {
                frameIndex = (frameIndex +
                    EntityAnimationFrameResolver.GetLoopPhaseOffset(entity, animation)) %
                    animation.Frames.Count;
            }

            frameIndex = useMobdTiming
                ? EntityAnimationFrameResolver.ResolveMobdFrameIndex(
                    frameIndex,
                    animation,
                    elapsedTime)
                : EntityAnimationFrameResolver.ResolveFrameIndex(
                    entity,
                    frameIndex,
                    animation.Frames.Count,
                    elapsedTime);
        }

        if ((uint)frameIndex >= (uint)animation.Frames.Count)
        {
            throw new InvalidOperationException(
                $"Entity {entity.Id} selects {role} frame {frameIndex}, but animation " +
                $"{animation.Index} of sprite {sprite.Id} contains {animation.Frames.Count} frames.");
        }

        return animation.Frames[frameIndex];
    }

    /// <summary>
    /// Applies the first frame-dependent attachment point to the primary frame anchor.
    /// </summary>
    /// <param name="entity">The entity owning the attached sprite.</param>
    /// <param name="primaryAnchor">The primary frame origin position in world coordinates.</param>
    /// <param name="primaryFrame">The current primary frame containing attachment metadata.</param>
    /// <returns>The secondary frame origin position in world coordinates.</returns>
    internal static Vector2 GetSecondaryAnchor(
        GameEntity entity,
        Vector2 primaryAnchor,
        GameSpriteFrame primaryFrame)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(primaryFrame);
        if (entity is Aircraft || primaryFrame.AttachmentPoints.Count == 0)
        {
            return primaryAnchor;
        }

        GameSpriteAttachmentPoint attachment = primaryFrame.AttachmentPoints[0];
        return primaryAnchor + new Vector2(attachment.X, attachment.Y);
    }

    /// <summary>
    /// Uses deterministic state time for one-shot transformations and presentation time for loops.
    /// </summary>
    /// <param name="structure">The structure selecting the animation clock.</param>
    /// <param name="presentationElapsedTime">The optional elapsed presentation time.</param>
    /// <returns>The elapsed time used to select the layer frame.</returns>
    internal static TimeSpan? GetBuildingLayerElapsedTime(
        StructureEntity structure,
        TimeSpan? presentationElapsedTime)
    {
        if (structure.State != StructureState.Transforming)
        {
            return presentationElapsedTime;
        }

        BuildingTransformationAnimation transformation = BuildingDefinitionCatalog
            .Get(structure.DefinitionId)
            .TransformationAnimation
            ?? throw new InvalidOperationException(
                $"Transforming building definition {structure.DefinitionId} has no transformation animation.");
        return transformation.GetElapsedAnimationTime(structure.StateElapsedTicks);
    }

    /// <summary>
    /// Uses a deterministic state clock for every sequence the simulation starts and ends.
    /// </summary>
    /// <param name="entity">The entity selecting the animation clock.</param>
    /// <param name="presentationElapsedTime">The optional elapsed presentation time.</param>
    /// <returns>The elapsed time used to select the frame.</returns>
    internal static TimeSpan? GetMobileLayerElapsedTime(
        GameEntity entity,
        TimeSpan? presentationElapsedTime)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity is DamageableEntity
            {
                DestructionPhase: DestructionPhase.InfantryDeath or DestructionPhase.InfantryBurning,
            } dying)
        {
            return TimeSpan.FromTicks(
                dying.DestructionElapsedTicks * TimeSpan.TicksPerSecond / GameRules.TicksPerSecond);
        }

        if (entity is MobileEntity { IsPreparingSuicide: true } suicide)
        {
            return TimeSpan.FromTicks(
                suicide.SuicidePreparationElapsedTicks *
                TimeSpan.TicksPerSecond /
                GameRules.TicksPerSecond);
        }

        // The idle pose is a one-shot sequence the simulation starts and ends, so it runs on
        // the same deterministic clock. Reading the shared presentation time instead would drop
        // the unit into the middle of a pose that has only just begun.
        if (entity is Infantry { IdlePoseKind: UnitIdlePoseKind.Pose } posing)
        {
            return TimeSpan.FromTicks(
                posing.IdlePoseElapsedTicks * TimeSpan.TicksPerSecond / GameRules.TicksPerSecond);
        }

        if (entity is not Aircraft
            {
                FlightState: AircraftFlightState.TakingOff or AircraftFlightState.Landing,
            } aircraft)
        {
            return presentationElapsedTime;
        }

        return presentationElapsedTime is null
            ? null
            : TimeSpan.FromTicks(
                aircraft.FlightStateElapsedTicks * TimeSpan.TicksPerSecond / GameRules.TicksPerSecond);
    }

    /// <summary>
    /// Selects the last frame of a tech bunker's opening animation, the raised platform that marks a spent bunker.
    /// </summary>
    /// <remarks>
    /// The simulation marks an opened bunker with animation 3, which the bunker sprite of the multiplayer maps does
    /// not have. For such a sprite the renderer resolves the open state itself, so the simulation state and its
    /// hashes stay as they are.
    /// </remarks>
    /// <param name="sprite">The bunker sprite.</param>
    /// <param name="bunker">The opened bunker.</param>
    /// <returns>The frame that shows the opened bunker.</returns>
    internal static GameSpriteFrame GetOpenedTechBunkerFrame(GameSprite sprite, TechBunker bunker)
    {
        GameSpriteAnimation animation = sprite.Animations.FirstOrDefault(
                candidate => candidate.Index == TechBunkerOpeningAnimationIndex)
            ?? throw new InvalidOperationException(
                $"Tech bunker {bunker.Id} uses sprite {sprite.Id} without an opening animation.");
        return animation.Frames[^1];
    }
}
