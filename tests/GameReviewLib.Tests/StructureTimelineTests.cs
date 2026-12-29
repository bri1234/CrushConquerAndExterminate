/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameRecordingLib.Records;
using GameReviewLib.Placement;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameReviewLib.Tests;

/// <summary>Verifies how structures are reconstructed from the events of a recording.</summary>
public sealed class StructureTimelineTests
{
    /// <summary>
    /// A deployed headquarters stands where its vehicle stood, a deployed extractor on its oil source, and a built
    /// power station on its anchor. The power station is under construction first, changes hands, and is removed.
    /// </summary>
    [Fact]
    public void TimelineFollowsTheLifecycleOfEveryStructure()
    {
        using var fixture = new RecordingFixture();
        Guid headquarters = Guid.NewGuid();
        Guid extractor = Guid.NewGuid();
        Guid station = Guid.NewGuid();
        var headquartersTile = new Point(11, 51);
        var extractorTile = new Point(15, 46);
        var stationTile = new Point(9, 45);
        fixture.Events.AddRange(
        [
            new EntityTransformedEvent(141, headquarters, 1, "Vehicle", 43, "Building", 73, null, headquartersTile),
            new StructureStateChangedEvent(172, headquarters, 1, 73, null, headquartersTile, StructureState.Transforming,
                StructureState.Operational),
            new EntityTransformedEvent(200, extractor, 1, "Vehicle", 46, "Building", 88, null, extractorTile),
            new EntityCreatedEvent(300, station, "Building", 1, 85, null, stationTile),
            new StructureStateChangedEvent(900, station, 1, 85, null, stationTile, StructureState.Constructing,
                StructureState.Operational),
            new OwnerChangedEvent(1200, station, "Building", 85, 1, 2),
            new EntityRemovedEvent(1500, station, "Building", 2, 85, null, stationTile, StructureState.Operational),
        ]);

        StructureTimeline timeline = StructureTimeline.Create(fixture.Load());

        RecordedStructure deployed = timeline.Structures.Single(structure => structure.Id == headquarters);
        Assert.Equal(FixedVector2.FromPixels(11 * 32, 51 * 32), deployed.Position);
        Assert.NotEqual(BuildingDefinitionCatalog.Get(73).Footprint.GetAnchorPosition(11, 51), deployed.Position);
        Assert.Equal(StructureState.Transforming, deployed.StateAt(150));
        Assert.Equal(StructureState.Operational, deployed.StateAt(172));
        Assert.Equal(BuildingDefinitionCatalog.Get(88).Footprint.GetAnchorPosition(15, 46),
            timeline.Structures.Single(structure => structure.Id == extractor).Position);

        RecordedStructure[] spans = [.. timeline.Structures.Where(structure => structure.Id == station)];
        Assert.Equal([1, 2], spans.Select(span => span.Owner));
        Assert.Equal(StructureState.Constructing, spans[0].StateAt(500));
        Assert.Equal(StructureState.Operational, spans[0].StateAt(900));
        Assert.False(spans[0].StandsAt(1200));
        Assert.Equal(StructureState.Operational, spans[1].StateAt(1300));
        Assert.False(spans[1].StandsAt(1500));
        Assert.Equal([141, 172, 200, 300, 900, 1200], timeline.ChangeTicks(1));
    }
}
