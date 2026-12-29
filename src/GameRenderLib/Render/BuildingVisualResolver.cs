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

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;

namespace GameCoreLib.Render;

/// <summary>
/// Resolves state-dependent building definitions into ordered sprite layers.
/// </summary>
internal static class BuildingVisualResolver
{
    /// <summary>
    /// Resolves the visual layers of one regular structure.
    /// </summary>
    /// <param name="structure">The structure whose current state is resolved.</param>
    /// <returns>Layers ordered from ground shadow through optional secondary sprite.</returns>
    internal static IReadOnlyList<BuildingVisualLayer> Resolve(StructureEntity structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(structure.DefinitionId);
        if (definition.SpriteId != structure.SpriteId)
        {
            throw new InvalidOperationException(
                $"Structure {structure.Id} uses sprite {structure.SpriteId}, but building definition " +
                $"{definition.Id} requires sprite {definition.SpriteId}.");
        }

        return structure.State switch
        {
            StructureState.Transforming => ResolveTransformation(definition),
            StructureState.Constructing => ResolveForwardConstruction(structure, definition),
            StructureState.Recycling =>
                ResolveConstruction(structure, definition),
            StructureState.Operational => ResolveOperational(structure, definition),
            StructureState.Destroying => [],
            _ => throw new InvalidOperationException(
                $"Structure {structure.Id} has unsupported state {structure.State}."),
        };
    }

    /// <summary>
    /// Resolves the ground shadow and deployment transformation.
    /// </summary>
    private static IReadOnlyList<BuildingVisualLayer> ResolveTransformation(BuildingDefinition definition)
    {
        BuildingTransformationAnimation transformation = definition.TransformationAnimation
            ?? throw new InvalidOperationException(
                $"Building definition {definition.Id} has no transformation animation.");
        var layers = new List<BuildingVisualLayer>(2);
        AddShadow(layers, definition);
        layers.Add(new BuildingVisualLayer(
            BuildingVisualLayerKind.Base,
            definition.SpriteId,
            transformation.AnimationIndex,
            isAnimated: true));
        return layers.AsReadOnly();
    }

    /// <summary>
    /// Resolves forward construction without presenting the completed operational phase early.
    /// </summary>
    private static IReadOnlyList<BuildingVisualLayer> ResolveForwardConstruction(
        StructureEntity structure,
        BuildingDefinition definition)
    {
        int phaseCount = definition.ConstructionAnimationIndices.Count;
        if (phaseCount > 1 &&
            definition.Family is BuildingFamily.Normal or BuildingFamily.Tower &&
            definition.ConstructionAnimationIndices[^1] == definition.OperationalBaseAnimationIndex)
        {
            phaseCount--;
        }

        int phase = structure.GetConstructionPhase(phaseCount);
        return ResolveConstruction(definition, phase);
    }

    /// <summary>
    /// Resolves the current forward construction or reverse recycling phase.
    /// </summary>
    private static IReadOnlyList<BuildingVisualLayer> ResolveConstruction(
        StructureEntity structure,
        BuildingDefinition definition)
    {
        int phase = structure.GetConstructionPhase(definition.ConstructionAnimationIndices.Count);
        return ResolveConstruction(definition, phase);
    }

    /// <summary>
    /// Resolves one selected construction phase.
    /// </summary>
    private static IReadOnlyList<BuildingVisualLayer> ResolveConstruction(
        BuildingDefinition definition,
        int phase)
    {
        var layers = new List<BuildingVisualLayer>(2);
        AddShadow(layers, definition);
        layers.Add(new BuildingVisualLayer(
            BuildingVisualLayerKind.Base,
            definition.SpriteId,
            definition.ConstructionAnimationIndices[phase]));
        return layers.AsReadOnly();
    }

    /// <summary>
    /// Resolves shadow, base, operating overlay, and optional tower head of a completed structure.
    /// </summary>
    private static IReadOnlyList<BuildingVisualLayer> ResolveOperational(
        StructureEntity structure,
        BuildingDefinition definition)
    {
        var layers = new List<BuildingVisualLayer>(4);
        AddShadow(layers, definition);

        switch (definition.Family)
        {
            case BuildingFamily.Normal:
                AddNormalBase(layers, structure, definition);
                AddOperatingOverlay(layers, structure, definition);
                break;

            case BuildingFamily.Tower:
                AddNormalBase(layers, structure, definition);
                AddTowerHead(layers, structure, definition);
                break;

            case BuildingFamily.Wall:
                AddWallBase(layers, structure, definition);
                break;

            case BuildingFamily.Barrier:
                AddBarrierBase(layers, structure, definition);
                break;

            default:
                throw new InvalidOperationException(
                    $"Building definition {definition.Id} has unsupported family {definition.Family}.");
        }

        return layers.AsReadOnly();
    }

    /// <summary>
    /// Adds the optional building shadow.
    /// </summary>
    private static void AddShadow(ICollection<BuildingVisualLayer> layers, BuildingDefinition definition)
    {
        if (definition.ShadowAnimationIndex is int animationIndex)
        {
            layers.Add(new BuildingVisualLayer(
                BuildingVisualLayerKind.Shadow,
                BuildingDefinitionCatalog.ShadowSpriteId,
                animationIndex));
        }
    }

    /// <summary>
    /// Adds the healthy or damage-dependent primary image of a normal building or tower.
    /// </summary>
    private static void AddNormalBase(
        ICollection<BuildingVisualLayer> layers,
        StructureEntity structure,
        BuildingDefinition definition)
    {
        int animationIndex = structure.DamageState switch
        {
            StructureDamageState.Healthy => definition.OperationalBaseAnimationIndex
                ?? throw new InvalidOperationException(
                    $"Building definition {definition.Id} has no operational base animation."),
            StructureDamageState.Damaged => GetDamageAnimation(definition, 0),
            StructureDamageState.Critical => GetDamageAnimation(definition, 1),
            _ => throw new InvalidOperationException(
                $"Structure {structure.Id} has unsupported damage state {structure.DamageState}."),
        };
        layers.Add(new BuildingVisualLayer(
            BuildingVisualLayerKind.Base,
            definition.SpriteId,
            animationIndex));
    }

    /// <summary>
    /// Gets a required damage animation from a definition.
    /// </summary>
    private static int GetDamageAnimation(BuildingDefinition definition, int index)
    {
        if ((uint)index >= (uint)definition.DamageAnimationIndices.Count)
        {
            throw new InvalidOperationException(
                $"Building definition {definition.Id} has no damage animation {index}.");
        }

        return definition.DamageAnimationIndices[index];
    }

    /// <summary>
    /// Adds the optional operating overlay, which runs continuously except on an idle repair bay.
    /// </summary>
    private static void AddOperatingOverlay(
        ICollection<BuildingVisualLayer> layers,
        StructureEntity structure,
        BuildingDefinition definition)
    {
        if (definition.OperationalOverlayAnimationIndex is int animationIndex)
        {
            layers.Add(new BuildingVisualLayer(
                BuildingVisualLayerKind.Overlay,
                definition.SpriteId,
                animationIndex,
                isAnimated: structure is not Building
                {
                    IsRepairBay: true,
                    IsRepairingVehicle: false,
                }));
        }
    }

    /// <summary>
    /// Adds a completed wall image selected by health and neighbor mask.
    /// </summary>
    private static void AddWallBase(
        ICollection<BuildingVisualLayer> layers,
        StructureEntity structure,
        BuildingDefinition definition)
    {
        bool healthy = (long)structure.HitPoints * 2 > structure.MaximumHitPoints;
        int directionTableIndex = healthy
            ? definition.HealthyDirectionTableIndex
                ?? throw new InvalidOperationException(
                    $"Wall definition {definition.Id} has no healthy direction table.")
            : definition.DamagedDirectionTableIndex
                ?? throw new InvalidOperationException(
                    $"Wall definition {definition.Id} has no damaged direction table.");
        layers.Add(new BuildingVisualLayer(
            BuildingVisualLayerKind.Base,
            definition.SpriteId,
            animationIndex: 0,
            directionTableIndex,
            structure.Direction));
    }

    /// <summary>
    /// Adds the default completed barrier or trap image.
    /// </summary>
    private static void AddBarrierBase(
        ICollection<BuildingVisualLayer> layers,
        StructureEntity structure,
        BuildingDefinition definition)
    {
        int animationIndex = (structure.IsActive
            ? definition.ActiveAnimationIndex
            : definition.OperationalBaseAnimationIndex)
            ?? throw new InvalidOperationException(
                $"Barrier definition {definition.Id} has no selected operational animation.");
        layers.Add(new BuildingVisualLayer(
            BuildingVisualLayerKind.Base,
            definition.SpriteId,
            animationIndex,
            isAnimated: true));
    }

    /// <summary>
    /// Adds the attached, independently directed tower-head sprite.
    /// </summary>
    private static void AddTowerHead(
        ICollection<BuildingVisualLayer> layers,
        StructureEntity structure,
        BuildingDefinition definition)
    {
        int spriteId = definition.SecondarySpriteId
            ?? throw new InvalidOperationException(
                $"Tower definition {definition.Id} has no secondary sprite.");
        SecondarySpriteState? state = structure.SecondarySprite;
        if (state is not null && state.SpriteId != spriteId)
        {
            throw new InvalidOperationException(
                $"Tower {structure.Id} uses secondary sprite {state.SpriteId}, but definition " +
                $"{definition.Id} requires sprite {spriteId}.");
        }

        // The head shows its firing table for as long as the shot lasts, the same way a
        // vehicle turret shows its firing bank.
        bool firing = structure is DamageableEntity { IsFiring: true };
        int? stateDirectionTableIndex = firing
            ? definition.SecondaryFiringDirectionTableIndex
            : definition.SecondaryOperationalDirectionTableIndex;
        int directionTableIndex = state?.DirectionTableIndex >= 0
            ? state.DirectionTableIndex
            : stateDirectionTableIndex
                ?? throw new InvalidOperationException(
                    $"Tower definition {definition.Id} has no {(firing ? "firing" : "operational")} " +
                    "direction table.");
        layers.Add(new BuildingVisualLayer(
            BuildingVisualLayerKind.Secondary,
            spriteId,
            state?.AnimationIndex ?? 0,
            directionTableIndex,
            state?.Direction ?? structure.Direction,
            state?.FrameIndex ?? 0,
            isAnimated: true));
    }
}
