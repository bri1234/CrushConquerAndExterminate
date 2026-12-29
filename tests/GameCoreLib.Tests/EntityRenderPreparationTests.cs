/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies that shared frame preparation preserves visibility, shadows, and ordering.</summary>
public sealed class EntityRenderPreparationTests
{
    /// <summary>Leaves effects, shadows and placement previews on the 2D sprite path.</summary>
    [Fact]
    public void ModelsReplaceOnlyEntityLayers()
    {
        Infantry infantry = CreateInfantry(1, 200);
        var item = new GroundRenderItem(infantry, GroundRenderItemKind.Entity, 200, 2, 0);
        Assert.True(ModelRenderer.IsModelLayer(item));
        Assert.False(ModelRenderer.IsModelLayer(item with { Kind = GroundRenderItemKind.Effect }));
        Assert.False(ModelRenderer.IsModelLayer(item with { Kind = GroundRenderItemKind.ProjectileShadow }));
        Assert.False(ModelRenderer.IsModelLayer(item with { IsPreview = true }));
    }

    /// <summary>Keeps every aircraft available for shadows and uses its height for the airborne pass.</summary>
    [Theory]
    [InlineData(AircraftFlightState.Parked, 0, false)]
    [InlineData(AircraftFlightState.TakingOff, 0, false)]
    [InlineData(AircraftFlightState.TakingOff, 1, true)]
    [InlineData(AircraftFlightState.Flying, 256, true)]
    [InlineData(AircraftFlightState.Landing, 1, true)]
    public void AircraftRemainAvailableForShadows(AircraftFlightState flightState, int height, bool airborne)
    {
        var aircraft = new Aircraft(FixedVector2.Zero, 100, 1, 124, 241);
        aircraft.RestoreFlightState(flightState, Fixed64.FromInt32(height), 0);
        Infantry infantry = CreateInfantry(1, 100);

        IReadOnlyList<GameEntity> prepared = EntityRenderer.PrepareEntities([aircraft, infantry], null);

        Assert.Equal(new GameEntity[] { aircraft, infantry }, prepared);
        Assert.Equal(airborne ? new GameEntity[] { aircraft } : [],
            prepared.Where(EntityRenderer.IsDrawnAboveMap));
    }

    /// <summary>Retains wrecks in the shared order and moves landed wrecks out of the airborne pass.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(128, true)]
    public void WreckHeightDeterminesItsPass(int height, bool airborne)
    {
        var wreck = new FallingAircraftWreckEntity(FixedVector2.Zero, 1, 241,
            new Guid("00000000-0000-0000-0000-000000000124"), 124, 0, height);
        IReadOnlyList<GameEntity> prepared = EntityRenderer.PrepareEntities([wreck], null);

        Assert.Same(wreck, Assert.Single(prepared));
        Assert.Equal(airborne, prepared.Any(EntityRenderer.IsDrawnAboveMap));
    }

    /// <summary>Excludes hidden entities and passengers even if their identifiers are visible.</summary>
    [Fact]
    public void VisibilityAndTransportFiltersApplyBeforeSorting()
    {
        Infantry visible = CreateInfantry(1, 200);
        Infantry hidden = CreateInfantry(2, 100);
        Infantry passenger = CreateInfantry(3, 0);
        passenger.SetContainerEntityId(visible.Id);

        Assert.Equal(new GameEntity[] { visible }, EntityRenderer.PrepareEntities(
            [hidden, passenger, visible], new HashSet<Guid> { visible.Id, passenger.Id }));
        Assert.Equal(new GameEntity[] { hidden, visible },
            EntityRenderer.PrepareEntities([visible, passenger, hidden], null));
        Assert.Empty(EntityRenderer.PrepareEntities([visible, hidden], new HashSet<Guid>()));
    }

    /// <summary>Keeps a docking tanker's depth independent of target visibility.</summary>
    [Fact]
    public void DockingTankerDepthDoesNotDependOnTargetVisibility()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(87);
        var building = new Building(FixedVector2.FromPixels(100, 100),
            definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
        var tanker = new Vehicle(FixedVector2.FromPixels(100, 1000), 100, 1, 48, 237);
        tanker.AssignTankerRoute(TankerState.BackingIntoOilExtractor, building.Id, tanker.Position);
        Infantry infantry = CreateInfantry(1, 500);
        GameEntity[] entities = [infantry, tanker, building];

        Assert.Equal(new GameEntity[] { building, infantry, tanker },
            EntityRenderer.PrepareEntities(entities, null));
        Assert.Equal(new GameEntity[] { infantry, tanker }, EntityRenderer.PrepareEntities(
            entities, new HashSet<Guid> { infantry.Id, tanker.Id }));
    }

    /// <summary>Preserves deterministic ID ties and the previous separately sorted airborne sequence.</summary>
    [Fact]
    public void AirborneSubsetRetainsDepthAndIdentifierOrder()
    {
        var first = new Aircraft(FixedVector2.Zero, 100, 1, 124, 241);
        var second = new Aircraft(FixedVector2.Zero, 100, 1, 124, 241);
        first.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000001"));
        second.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000002"));
        first.RestoreFlightState(AircraftFlightState.Flying, Fixed64.FromInt32(256), 0);
        second.RestoreFlightState(AircraftFlightState.Flying, Fixed64.FromInt32(256), 0);
        var wreck = new FallingAircraftWreckEntity(FixedVector2.FromPixels(0, 100),
            1, 241, first.Id, 124, 0, 128);
        GameEntity[] entities = [wreck, second, CreateInfantry(3, 200), first];

        IReadOnlyList<GameEntity> prepared = EntityRenderer.PrepareEntities(entities, null);

        Assert.Equal(new GameEntity[] { first, second, wreck }, prepared.Where(EntityRenderer.IsDrawnAboveMap));
        Assert.Equal(EntityRenderer.OrderEntities(entities.Where(EntityRenderer.IsDrawnAboveMap)),
            prepared.Where(EntityRenderer.IsDrawnAboveMap));
    }

    /// <summary>Refreshes visibility, movement, additions, removals, transport state, and map replacement each frame.</summary>
    [Fact]
    public void NextFrameUsesCurrentMapAndVisibility()
    {
        var map = new GameMap(100, 100);
        Infantry first = CreateInfantry(1, 100);
        Infantry second = CreateInfantry(2, 200);
        map.AddEntity(first);
        map.AddEntity(second);
        var visibleIds = new HashSet<Guid> { first.Id };
        Assert.Equal(new GameEntity[] { first }, EntityRenderer.PrepareEntities(map.Entities, visibleIds));

        visibleIds.Add(second.Id);
        second.Position = FixedVector2.Zero;
        Assert.Equal(new GameEntity[] { second, first }, EntityRenderer.PrepareEntities(map.Entities, visibleIds));

        first.SetContainerEntityId(second.Id);
        Assert.Equal(new GameEntity[] { second }, EntityRenderer.PrepareEntities(map.Entities, visibleIds));
        first.SetContainerEntityId(null);
        map.RemoveEntity(second);
        Infantry added = CreateInfantry(3, 50);
        map.AddEntity(added);
        visibleIds.Add(added.Id);
        Assert.Equal(new GameEntity[] { added, first }, EntityRenderer.PrepareEntities(map.Entities, visibleIds));

        var replacement = new GameMap(100, 100);
        Infantry restored = CreateInfantry(1, 300);
        replacement.AddEntity(restored);
        Assert.Same(restored, Assert.Single(EntityRenderer.PrepareEntities(replacement.Entities, visibleIds)));
    }

    /// <summary>Reads the map once while the two render passes can consume the prepared list independently.</summary>
    [Fact]
    public void SeparatePassesReuseOnePreparedList()
    {
        int enumerations = 0;
        var aircraft = new Aircraft(FixedVector2.Zero, 100, 1, 124, 241);
        aircraft.RestoreFlightState(AircraftFlightState.Flying, Fixed64.FromInt32(256), 0);

        /// <summary>Counts source enumeration independently of consumption by each pass.</summary>
        IEnumerable<GameEntity> Source()
        {
            enumerations++;
            yield return aircraft;
        }

        IReadOnlyList<GameEntity> prepared = EntityRenderer.PrepareEntities(Source(), null);
        Assert.Same(aircraft, Assert.Single(prepared.OfType<Aircraft>()));
        Assert.Same(aircraft, Assert.Single(prepared, EntityRenderer.IsDrawnAboveMap));
        Assert.Equal(1, enumerations);
    }

    /// <summary>Creates an infantry unit with an explicit identity and vertical position.</summary>
    private static Infantry CreateInfantry(int id, int y)
    {
        var infantry = new Infantry(FixedVector2.FromPixels(100, y), 100, 1, 6, 212);
        infantry.RestorePersistentState(new Guid(id, 0, 0, new byte[8]));
        return infantry;
    }
}
