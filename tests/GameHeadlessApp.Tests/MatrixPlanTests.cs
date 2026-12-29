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

using GameCoreLib.Multiplayer.Lobby;
using Xunit;

namespace GameHeadlessApp.Tests;

/// <summary>Verifies reading, validation, and expansion of matrix plan files.</summary>
public sealed class MatrixPlanTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cce-plan-" + Guid.NewGuid());

    /// <summary>Creates the directory that holds the plan files of a test.</summary>
    public MatrixPlanTests() => Directory.CreateDirectory(_directory);

    /// <summary>Removes the plan files.</summary>
    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>Verifies that defaults apply and relative paths are resolved against the plan file.</summary>
    [Fact]
    public void PlanResolvesRelativePathsAndKeepsDefaults()
    {
        MatrixPlan plan = MatrixPlan.Load(Write("""
            {
              "output": "out",
              "maps": ["MLTI_02"],
              "seeds": [1],
              "baseline": "old/summary.json",
              "rules": { "resources": 3000, "oilDeposits": "high" }
            }
            """));

        Assert.Equal(Path.Combine(_directory, "out"), plan.Output);
        Assert.Equal(Path.Combine(_directory, "old", "summary.json"), plan.Baseline);
        Assert.Null(plan.Thresholds);
        Assert.Equal(23000, plan.MaxTicks);
        Assert.Equal(3000, plan.Rules.Resources);
        Assert.Equal(MultiplayerOilDeposits.High, plan.Rules.OilDeposits);
        Assert.Equal(MultiplayerFogOfWarMode.Off, plan.Rules.FogOfWarMode);
        Assert.True(plan.Rules.FlowFieldsEnabled);
    }

    /// <summary>Verifies that every combination becomes one run with a stable name.</summary>
    [Fact]
    public void EveryCombinationBecomesOneRun()
    {
        MatrixPlan plan = MatrixPlan.Load(Write("""
            {
              "output": "out",
              "maps": ["MLTI_02", "MLTI_05"],
              "players": ["1:remnants:normal,2:mechanoids:none"],
              "startPositions": ["1:0,2:1", null],
              "seeds": [7, 8]
            }
            """));

        MatrixRunPlan[] runs = plan.EnumerateRuns().ToArray();

        Assert.Equal(8, runs.Length);
        Assert.Equal("MLTI_02-p1-s1-seed7", runs[0].RunId);
        Assert.Null(runs.Single(run => run.RunId == "MLTI_05-p1-s2-seed8").StartPositions);
        Assert.Equal(runs.Length, runs.Select(run => run.RunId).Distinct().Count());
    }

    /// <summary>Verifies that a plan without maps or seeds is rejected.</summary>
    [Fact]
    public void IncompletePlanIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => MatrixPlan.Load(Write("""{ "output": "out", "maps": [], "seeds": [1] }""")));
    }

    /// <summary>Writes a plan file.</summary>
    /// <param name="content">The JSON content.</param>
    /// <returns>The path of the plan file.</returns>
    private string Write(string content)
    {
        string path = Path.Combine(_directory, "plan.json");
        File.WriteAllText(path, content);
        return path;
    }
}
