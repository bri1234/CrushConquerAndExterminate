/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameApp.Diagnostics;
using GameApp.GameScreen;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies visibility, immutable responses, event cursors, and independent diagnostic ownership.</summary>
public sealed class DiagnosticStateReaderTests
{
    /// <summary>Player snapshots hide unseen enemies while explicit developer snapshots include them.</summary>
    [Fact]
    public void SnapshotRespectsPerspectiveAndRetainsDetachedNumericValues()
    {
        var state = DiagnosticTestScenario.CreateState();
        using var reader = new DiagnosticStateReader();
        reader.Update(state, 1, true, false);
        ulong hash = GameStateHasher.Compute(state);
        var response = reader.Read(new DiagnosticQuery("snapshot", 1));
        var omniscient = DiagnosticTestScenario.Json(reader.Read(new DiagnosticQuery("snapshot", 1, true)));
        Assert.Equal(hash, GameStateHasher.Compute(state));
        Assert.Equal(2, omniscient.GetProperty("map").GetProperty("mobileUnits").GetArrayLength());
        var unit = state.Map.Entities.OfType<Vehicle>().Single(unit => unit.OwnerId == 1);
        unit.ApplyDamage(10);
        state.Production.Players[1].AddResources(500);
        var json = DiagnosticTestScenario.Json(response);
        Assert.Equal(0, json.GetProperty("tick").GetInt32());
        Assert.Equal(5000, json.GetProperty("resources").GetInt32());
        var map = json.GetProperty("map");
        Assert.Equal(4096, map.GetProperty("terrain").GetArrayLength());
        var own = Assert.Single(map.GetProperty("mobileUnits").EnumerateArray());
        Assert.Equal(100, own.GetProperty("hitPoints").GetInt32());
        Assert.Equal(128, own.GetProperty("position").GetProperty("x").GetDecimal());
        Assert.Contains(map.GetProperty("visibility").EnumerateArray(), tile => tile.GetInt32() == (int)FogOfWarTileState.Unexplored);
        var hidden = state.Map.Entities.OfType<Vehicle>().Single(unit => unit.OwnerId == 2);
        Assert.Equal(404, reader.Read(new DiagnosticQuery("entity", 1, EntityId: hidden.Id)).Status);
        Assert.Equal(200, reader.Read(new DiagnosticQuery("entity", 1, true, EntityId: hidden.Id)).Status);
        Assert.Equal(404, reader.Read(new DiagnosticQuery("snapshot", 8)).Status);
    }

    /// <summary>Reads bound to a replaced match are rejected, and no match leaves only the summary.</summary>
    [Fact]
    public void MatchReplacementIsExplicit()
    {
        using var reader = new DiagnosticStateReader();
        reader.Update(DiagnosticTestScenario.CreateState(), 1, true, false);
        var oldMatch = DiagnosticTestScenario.Json(reader.Read(new DiagnosticQuery("summary"))).GetProperty("matchId").GetGuid();
        Assert.Equal(200, reader.Read(new DiagnosticQuery("snapshot", MatchId: oldMatch)).Status);
        reader.Update(DiagnosticTestScenario.CreateState(), 1, true, false);
        Assert.Equal(409, reader.Read(new DiagnosticQuery("snapshot", MatchId: oldMatch)).Status);
        reader.Update(null, 0, false, false);
        Assert.False(DiagnosticTestScenario.Json(reader.Read(new DiagnosticQuery("summary"))).GetProperty("hasMatch").GetBoolean());
        Assert.Equal(409, reader.Read(new DiagnosticQuery("snapshot")).Status);
    }
}
