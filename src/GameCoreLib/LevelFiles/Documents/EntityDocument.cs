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

using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.Enums;

namespace GameCoreLib.LevelFiles.Documents;

/// <summary>
/// Describes common and subtype-specific state for one persisted game entity.
/// </summary>
internal sealed class EntityDocument
{
    /// <summary>
    /// The serialized type discriminator for buildings.
    /// </summary>
    internal const string BuildingType = "building";

    /// <summary>
    /// The serialized type discriminator for towers.
    /// </summary>
    internal const string TowerType = "tower";

    /// <summary>
    /// The serialized type discriminator for fences.
    /// </summary>
    internal const string FenceType = "fence";

    /// <summary>
    /// The serialized type discriminator for vehicles.
    /// </summary>
    internal const string VehicleType = "vehicle";

    /// <summary>
    /// The serialized type discriminator for infantry.
    /// </summary>
    internal const string InfantryType = "infantry";

    /// <summary>
    /// The serialized type discriminator for aircraft.
    /// </summary>
    internal const string AircraftType = "aircraft";

    /// <summary>
    /// The serialized type discriminator for oil patches.
    /// </summary>
    internal const string OilPatchType = "oilPatch";

    /// <summary>
    /// The serialized type discriminator for technology bunkers.
    /// </summary>
    internal const string TechBunkerType = "techBunker";

    /// <summary>Gets or sets the activation deadline of a dormant level unit.</summary>
    public int? ActivationTick { get; set; }

    /// <summary>Gets or sets whether enemy sight may wake a dormant level unit.</summary>
    public bool? WakeOnEnemySight { get; set; }

    /// <summary>Gets or sets whether a technology bunker is already spent.</summary>
    public bool? IsBunkerOpened { get; set; }

    /// <summary>Gets or sets a bunker's pending or released unit reward.</summary>
    public int? BunkerRewardDefinitionId { get; set; }

    /// <summary>Gets or sets the placement order of an impact crater.</summary>
    public int? CraterSequence { get; set; }

    /// <summary>
    /// The serialized type discriminator for permanent ground marks.
    /// </summary>
    internal const string GroundDecalType = "groundDecal";

    /// <summary>
    /// The serialized type discriminator for transient visual effects.
    /// </summary>
    internal const string VisualEffectType = "visualEffect";

    /// <summary>
    /// The serialized type discriminator for projectiles.
    /// </summary>
    internal const string ProjectileType = "projectile";

    /// <summary>
    /// The serialized type discriminator for the bolt of a beam weapon.
    /// </summary>
    internal const string BeamEffectType = "beamEffect";

    /// <summary>The serialized type discriminator for a procedural wave.</summary>
    internal const string WaveEffectType = "waveEffect";

    /// <summary>The serialized type discriminator for a falling aircraft wreck.</summary>
    internal const string FallingAircraftWreckType = "fallingAircraftWreck";

    /// <summary>
    /// Gets or sets the entity subtype discriminator.
    /// </summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the stable entity identifier.
    /// </summary>
    public Guid Id
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the state of the entity's deterministic random stream.
    /// </summary>
    /// <remarks>
    /// Zero, and an absent value in an older archive, mean that the stream has not been
    /// seeded yet; the map seeds it when the entity is added.
    /// </remarks>
    public uint RandomState
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the entity position in world pixels.
    /// </summary>
    public VectorDocument? Position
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
    /// Gets or sets the required stable CCS sprite identifier.
    /// </summary>
    public int? SpriteId
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the required direct animation identifier.
    /// </summary>
    public int? AnimationIndex
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the required direction-table identifier, where minus one disables directional selection.
    /// </summary>
    public int? DirectionTableIndex
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the required zero-based direction.
    /// </summary>
    public int? Direction
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the required eight-bit clockwise body angle of a mobile entity.
    /// </summary>
    public int? BodyAngle
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the required zero-based animation-frame index.
    /// </summary>
    public int? FrameIndex
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the optional state of a permanently attached secondary sprite.
    /// </summary>
    public SecondarySpriteDocument? SecondarySprite
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the optional electric arc an energy fence holds towards its right neighbour.
    /// </summary>
    public FenceArcDocument? ArcToRight
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the optional electric arc an energy fence holds towards the pylon below.
    /// </summary>
    public FenceArcDocument? ArcDown
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the maximum hit points of a damageable entity.
    /// </summary>
    public int? MaximumHitPoints
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the current hit points of a damageable entity.
    /// </summary>
    public int? HitPoints
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the stable source unit- or building-definition identifier.
    /// </summary>
    public int? DefinitionId
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the lifecycle state of a structure.
    /// </summary>
    public StructureState? State
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the raw normalized construction progress of a structure.
    /// </summary>
    public long? ConstructionProgressRaw
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the elapsed deterministic ticks in the current structure state.
    /// </summary>
    public int? StateElapsedTicks
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the resource credit applied when structure recycling completes.
    /// </summary>
    public int? RecyclingRefund
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets whether a switchable completed structure is active.
    /// </summary>
    public bool? IsActive
    {
        get; set;
    }

    /// <summary>Gets or sets whether a production order controls construction progress.</summary>
    public bool? IsProductionManaged
    {
        get; set;
    }

    /// <summary>Gets or sets the per-building upgrade level.</summary>
    public int? UpgradeLevel
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the tower variant.
    /// </summary>
    public TowerKind? TowerKind
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the fence variant.
    /// </summary>
    public FenceKind? FenceKind
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the current target of a tower, pending mobile action, or occupied oil source.
    /// </summary>
    public Guid? TargetEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets a tower's player-assigned target, separate from its current target.</summary>
    public Guid? OrderedTargetEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets the transport carrying a mobile entity.</summary>
    public Guid? ContainerEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets whether a transporter is still waiting to put its passengers out.</summary>
    public bool? IsUnloadRequested
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the entity-targeted action pending on a mobile unit.
    /// </summary>
    public UnitActionKind? PendingActionKind
    {
        get; set;
    }

    /// <summary>Gets or sets the point a forced attack without a target entity fires at.</summary>
    public VectorDocument? AttackGroundPosition
    {
        get; set;
    }

    /// <summary>Gets or sets the outside origin of a scripted building-repair entry.</summary>
    public VectorDocument? RepairEntryOrigin
    {
        get; set;
    }

    /// <summary>Gets or sets the remaining cooldown in 30-Hz steps.</summary>
    public int? AttackCooldownSteps
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets how many shots of the current volley have already been fired.
    /// </summary>
    public int? VolleyShotIndex
    {
        get; set;
    }

    /// <summary>Gets or sets the optional secondary channel's remaining cooldown in 30 Hz steps.</summary>
    public int? SecondaryAttackCooldownSteps
    {
        get; set;
    }

    /// <summary>Gets or sets the optional secondary channel's current volley position.</summary>
    public int? SecondaryVolleyShotIndex
    {
        get; set;
    }

    /// <summary>Gets or sets which muzzle group of the primary channel fires next.</summary>
    public int? MuzzleGroupIndex
    {
        get; set;
    }

    /// <summary>Gets or sets which muzzle group of the secondary channel fires next.</summary>
    public int? SecondaryMuzzleGroupIndex
    {
        get; set;
    }

    /// <summary>Gets or sets the remaining firing duration in 30 Hz steps.</summary>
    public int? FiringSteps
    {
        get; set;
    }

    /// <summary>Gets or sets the rational combat clock remainder.</summary>
    public int? CombatStepRemainder
    {
        get; set;
    }

    /// <summary>Gets or sets the initial aim selecting the retained firing animation clock.</summary>
    public byte? FiringStartAngle
    {
        get; set;
    }

    /// <summary>Gets or sets how long a unit may still spend leaving its producer.</summary>
    public int? LeavingProducerTicks
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the gathering point a unit heads for after leaving its producer.
    /// </summary>
    public VectorDocument? RallyPointDestination
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets how many shots the entity has fired in total.
    /// </summary>
    public uint? ShotSequence
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the total damage the entity has dealt to enemies.
    /// </summary>
    public int? Experience
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the veteran rank from zero through two.
    /// </summary>
    public int? VeteranRank
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the fractional hit points a regenerating entity has accumulated.
    /// </summary>
    public int? RegenerationAccumulator
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the identifier of the weapon that fired a projectile.
    /// </summary>
    public int? WeaponId
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the identifier of the entity that fired a projectile.
    /// </summary>
    public Guid? ShooterId
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the position a projectile is travelling to.
    /// </summary>
    public VectorDocument? TargetPosition
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the immutable point from which a projectile's trajectory started.
    /// </summary>
    public VectorDocument? ProjectileLaunchPosition
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the five class damage values a projectile carries.
    /// </summary>
    public int[]? ProjectileDamage
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the number of completed flight ticks of a projectile.
    /// </summary>
    public int? ProjectileElapsedTicks
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the total number of flight ticks of a projectile.
    /// </summary>
    public int? ProjectileTotalFlightTicks
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the peak height of a ballistic projectile in pixels.
    /// </summary>
    public int? ProjectileApexHeightInPixels
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the height a projectile started at, in pixels.
    /// </summary>
    public int? ProjectileLaunchHeightInPixels
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the height a projectile's blast goes off at, in pixels.
    /// </summary>
    public int? ProjectileImpactHeightInPixels
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the polyline nodes of a beam bolt.
    /// </summary>
    public VectorDocument[]? BeamNodes
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the colour style of a beam bolt.
    /// </summary>
    public int? BeamStyle
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the total number of ticks a beam bolt is visible.
    /// </summary>
    public int? BeamDurationTicks
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the number of completed ticks of a beam bolt.
    /// </summary>
    public int? BeamElapsedTicks
    {
        get; set;
    }

    /// <summary>Gets or sets the final radius of a procedural wave.</summary>
    public int? WaveMaximumRadiusInPixels
    {
        get; set;
    }

    /// <summary>Gets or sets the total lifetime of a procedural wave.</summary>
    public int? WaveDurationTicks
    {
        get; set;
    }

    /// <summary>Gets or sets the elapsed lifetime of a procedural wave.</summary>
    public int? WaveElapsedTicks
    {
        get; set;
    }

    /// <summary>Gets or sets the source aircraft identifier of a falling wreck.</summary>
    public Guid? WreckSourceEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets the current height of a falling wreck.</summary>
    public int? WreckHeightInPixels
    {
        get; set;
    }

    /// <summary>Gets or sets the positive vertical fall speed of an aircraft wreck.</summary>
    public int? WreckFallSpeedInPixelsPerTick
    {
        get; set;
    }

    /// <summary>Gets or sets the retained horizontal velocity of an aircraft wreck.</summary>
    public VectorDocument? WreckHorizontalVelocity
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the movement destination for a mobile entity.
    /// </summary>
    public VectorDocument? Destination
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the current velocity for a mobile entity.
    /// </summary>
    public VectorDocument? Velocity
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the remaining world-space navigation waypoints of a mobile entity.
    /// </summary>
    public List<VectorDocument>? NavigationPath
    {
        get; set;
    }

    /// <summary>Gets or sets the remaining stops of a mobile entity's route.</summary>
    public List<VectorDocument>? RouteWaypoints
    {
        get; set;
    }

    /// <summary>Gets or sets the identifier shared by the units of one route.</summary>
    public uint? RoutePathId
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the consecutive blocked movement ticks of a mobile entity.
    /// </summary>
    public int? BlockedMovementTicks
    {
        get; set;
    }

    /// <summary>Gets or sets the unit a mobile entity currently gives way to.</summary>
    public Guid? YieldingToEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets elapsed ticks of an active suicide preparation, or minus one.</summary>
    public int? SuicidePreparationElapsedTicks
    {
        get; set;
    }

    /// <summary>Gets or sets the prepared self-destruct weapon, or minus one.</summary>
    public int? SuicideWeaponId
    {
        get; set;
    }

    /// <summary>Gets or sets the stored impact point of an active suicide preparation.</summary>
    public VectorDocument? SuicideTargetPosition
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the optional raw 32.32 height of an aircraft above the map.
    /// </summary>
    public long? HeightRaw
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the current stage of an aircraft's flight cycle.
    /// </summary>
    public AircraftFlightState? FlightState
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the completed simulation ticks an aircraft spent in its flight stage.
    /// </summary>
    public int? FlightStateElapsedTicks
    {
        get; set;
    }

    /// <summary>Gets or sets a bomber's launch site, rack counters and ground service timer.</summary>
    public BomberSortieDocument? Bomber { get; set; }

    /// <summary>Gets or sets the weapons upgrade level captured when a unit was produced.</summary>
    public int? ArmorUpgradeLevel
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the configuration word of a modular prototype, or zero for a regular unit.
    /// </summary>
    public int? PrototypeConfigurationWord
    {
        get; set;
    }

    /// <summary>Gets or sets the repair-bay order of a vehicle, when it has one.</summary>
    public RepairBayDocument? RepairBay
    {
        get; set;
    }

    /// <summary>Gets or sets the idle behaviour of an infantry unit, when it carries one.</summary>
    public UnitIdleBehaviorDocument? IdleBehavior
    {
        get; set;
    }

    /// <summary>Gets or sets the oil content of a tanker vehicle.</summary>
    public int? TankContent
    {
        get; set;
    }

    /// <summary>Gets or sets whether a tanker follows automatic or player control.</summary>
    public TankerControlMode? TankerControlMode
    {
        get; set;
    }

    /// <summary>Gets or sets the movement or delivery phase of a tanker vehicle.</summary>
    public TankerState? TankerState
    {
        get; set;
    }

    /// <summary>Gets or sets the structure reserved by a tanker vehicle.</summary>
    public Guid? TankerTargetEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets the oil extractor half of a tanker's automatic shuttle.</summary>
    public Guid? AutomaticOilExtractorId
    {
        get; set;
    }

    /// <summary>Gets or sets the power station half of a tanker's automatic shuttle.</summary>
    public Guid? AutomaticPowerStationId
    {
        get; set;
    }

    /// <summary>Gets or sets the arrival ticket ordering a tanker in a structure queue.</summary>
    public int? TankerQueueTicket
    {
        get; set;
    }

    /// <summary>Gets or sets the structure queued while a tanker leaves its current structure.</summary>
    public Guid? PendingTankerTargetEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets the destination queued while a tanker leaves its structure.</summary>
    public VectorDocument? PendingTankerDestination
    {
        get; set;
    }

    /// <summary>Gets or sets the captured 16.16 tanker oil conversion factor.</summary>
    public int? TankerOilConversionFactor
    {
        get; set;
    }

    /// <summary>Gets or sets unpaid 16.16 resource credit from tanker oil already consumed.</summary>
    public int? TankerConversionRemainder
    {
        get; set;
    }

    /// <summary>Gets or sets the remaining loading delay of a tanker.</summary>
    public int? TankerLoadingDelaySteps
    {
        get; set;
    }

    /// <summary>Gets or sets the resources still payable during tanker unloading.</summary>
    public int? TankerUnloadResources
    {
        get; set;
    }

    /// <summary>Gets or sets the remaining oil content of an oil source or extractor building.</summary>
    public int? OilContent
    {
        get; set;
    }

    /// <summary>Gets or sets whether an oil source or extractor building has unlimited content.</summary>
    public bool? IsOilUnlimited
    {
        get; set;
    }

    /// <summary>Gets or sets whether an oil source is alight.</summary>
    public bool? IsBurning
    {
        get; set;
    }

    /// <summary>Gets or sets the remaining ticks until a burning oil source pulses again.</summary>
    public int? BurnCooldownTicks
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets where the finished units of a producing building gather.
    /// </summary>
    public VectorDocument? RallyPoint
    {
        get; set;
    }

    /// <summary>Gets or sets the active repair work retained by a building.</summary>
    public List<BuildingRepairOperationDocument>? RepairOperations
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the positive frame count of a transient visual effect.
    /// </summary>
    public int? EffectFrameCount
    {
        get; set;
    }

    /// <summary>Gets or sets the positive decoded MOBD timing value of a visual effect.</summary>
    public uint? EffectTimingValue
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the elapsed ticks of a transient visual effect.
    /// </summary>
    public int? EffectElapsedTicks
    {
        get; set;
    }

    /// <summary>Gets or sets the optional raw MOBD selector used instead of an animation index.</summary>
    public int? RawAnimationSelector
    {
        get; set;
    }

    /// <summary>Gets or sets the deterministic destruction stage of a damageable entity.</summary>
    public DestructionPhase? DestructionPhase
    {
        get; set;
    }

    /// <summary>Gets or sets the visual cause of a damageable entity's death.</summary>
    public EntityDeathCause? DeathCause
    {
        get; set;
    }

    /// <summary>Gets or sets elapsed ticks in the current destruction stage.</summary>
    public int? DestructionElapsedTicks
    {
        get; set;
    }

    /// <summary>Gets or sets the stage-specific destruction event counter.</summary>
    public int? DestructionStep
    {
        get; set;
    }

    /// <summary>Gets or sets the next deterministic child-effect sequence.</summary>
    public uint? EffectSequence
    {
        get; set;
    }

    /// <summary>Gets or sets the direct sound selected for a death, or minus one.</summary>
    public int? DestructionSoundId
    {
        get; set;
    }

    /// <summary>Gets or sets the eight absolute event ticks of a large building destruction.</summary>
    public int[]? DestructionEventTicks
    {
        get; set;
    }

    /// <summary>Gets or sets a transient effect's direct sound identifier.</summary>
    public int? EffectSoundId
    {
        get; set;
    }

    /// <summary>Gets or sets a transient effect's visual height in pixels.</summary>
    public int? EffectHeightInPixels
    {
        get; set;
    }

    /// <summary>Gets or sets whether a wreck applies crash damage on impact.</summary>
    public bool? WreckAppliesCrashDamage
    {
        get; set;
    }

    /// <summary>Gets or sets whether a wreck belongs to the Orion X path.</summary>
    public bool? WreckIsOrionX
    {
        get; set;
    }

    /// <summary>Gets or sets the wreck's aftermath counter.</summary>
    public int? WreckAftermathTicksRemaining
    {
        get; set;
    }

    /// <summary>Gets or sets the next aircraft explosion child sequence.</summary>
    public uint? WreckExplosionSequence
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the weapon whose impact created a visual effect, or minus one.
    /// </summary>
    public int? EffectSourceWeaponId
    {
        get; set;
    }
}

/// <summary>Persists one bomber sortie across saved games and lockstep snapshots.</summary>
internal sealed record BomberSortieDocument(VectorDocument Home, int CompletedPasses, int Released,
    bool Returning, int ReloadTicks);
