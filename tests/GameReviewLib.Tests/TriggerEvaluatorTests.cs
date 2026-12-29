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

using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using GameRecordingLib;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameReviewLib.Tests;

/// <summary>Verifies the review triggers on small synthetic recordings.</summary>
public sealed class TriggerEvaluatorTests : IDisposable
{
    private readonly RecordingFixture _fixture = new();

    /// <summary>Removes the synthetic recording.</summary>
    public void Dispose() => _fixture.Dispose();

    /// <summary>Verifies that the first power station is compared with its nominal build time.</summary>
    /// <param name="operationalTick">The tick the power station becomes operational.</param>
    /// <param name="fires">Whether the trigger is expected to fire.</param>
    [Theory]
    [InlineData(3000, true)]
    [InlineData(1700, false)]
    public void FirstIncomeComparesTheNominalBuildTime(int operationalTick, bool fires)
    {
        var station = Guid.NewGuid();
        _fixture.LastTick = 4000;
        _fixture.AddEmptySamples();
        _fixture.Events.Add(new EntityCreatedEvent(0, station, "Building", 1, RecordingFixture.PowerStationId, null,
            new Point(8, 8)));
        _fixture.Events.Add(new StructureStateChangedEvent(operationalTick, station, 1,
            RecordingFixture.PowerStationId, null, new Point(8, 8), StructureState.Constructing,
            StructureState.Operational));

        Assert.Equal(fires, Findings("FirstIncome").Any());
    }

    /// <summary>
    /// Verifies that an armed unit counts against a waiting power station only when its order comes first, because
    /// the game serves orders by identifier when the money runs short.
    /// </summary>
    /// <param name="armedOrderNumber">The last digit of the armed order's identifier; the station's is 2.</param>
    /// <param name="fires">Whether the trigger is expected to fire.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public void MilitaryVersusEconomyCountsOnlyOrdersAheadOfTheStation(int armedOrderNumber, bool fires)
    {
        var station = new OilBuildingSample(Guid.NewGuid(), RecordingFixture.PowerStationId, new Point(8, 8),
            StructureState.Constructing, 0, false);
        OrderSample[] orders =
        [
            new(new Guid("00000000-0000-0000-0000-000000000002"), Guid.NewGuid(), ProductionOrderKind.Product,
                RecordingFixture.PowerStationId, "power station", 1, 0, 300, 600, false),
            new(new Guid($"00000000-0000-0000-0000-00000000000{armedOrderNumber}"), Guid.NewGuid(),
                ProductionOrderKind.Product, RecordingFixture.DirtBikeId, "dirt bike", 1, 0, 200, 200, false),
        ];
        for (int tick = 0; tick <= _fixture.LastTick; tick += 200)
        {
            _fixture.Samples[tick] = RecordingFixture.Sample(stations: [station], orders: orders);
        }

        Assert.Equal(fires, Findings("MilitaryVersusEconomy").Any());
    }

    /// <summary>Verifies that an extractor with oil but without a tanker fires once per idle span.</summary>
    [Fact]
    public void IdleSourceFiresForAnExtractorWithoutTanker()
    {
        var extractor = Guid.NewGuid();
        var tanker = new TankerSample(Guid.NewGuid(), TankerState.Loading, 0, extractor, null, extractor,
            TankerControlMode.Automatic, new Point(6, 6));
        for (int tick = 0; tick <= _fixture.LastTick; tick += 200)
        {
            _fixture.Samples[tick] = RecordingFixture.Sample(tankers: tick < 400 ? [tanker] : [],
                extractors: [RecordingFixture.Extractor(extractor, new Point(6, 6))]);
        }

        TriggerFinding finding = Assert.Single(Findings("IdleSource"));
        Assert.Equal(400, finding.Tick);
        Assert.Null(finding.EndTick);
    }

    /// <summary>Verifies that a long pause after regular deliveries is reported until the end.</summary>
    [Fact]
    public void IncomeGapFiresAfterRegularDeliveries()
    {
        _fixture.LastTick = 3000;
        _fixture.AddEmptySamples();
        foreach (int tick in new[] { 200, 400, 600, 800, 1000 })
        {
            _fixture.Events.Add(new OilDeliveredEvent(tick, Guid.NewGuid(), 1, null, null, 400));
        }

        TriggerFinding finding = Assert.Single(Findings("IncomeGap"));
        Assert.Equal(1000, finding.Tick);
        Assert.Null(finding.EndTick);
    }

    /// <summary>Verifies that an expansion is compared with the cheapest free source on the own side.</summary>
    /// <param name="chosenCost">The route cost of the chosen source.</param>
    /// <param name="fires">Whether the trigger is expected to fire.</param>
    [Theory]
    [InlineData(560, true)]
    [InlineData(150, false)]
    public void ExpansionComparesTheRouteCosts(int chosenCost, bool fires)
    {
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();
        _fixture.AddEmptySamples();
        _fixture.Events.Add(RouteCosts(10, first, ("headquarters", null, [(new Point(6, 6), 20, first)])));
        _fixture.Events.Add(RouteCosts(900, second, ("powerStation", Guid.NewGuid(),
        [
            (new Point(6, 6), 20, first),
            (new Point(40, 6), chosenCost, second),
            (new Point(12, 14), 120, null),
            (new Point(50, 50), 90, null),
        ])));

        TriggerFinding[] findings = Findings("Expansion");

        Assert.Equal(fires, findings.Length == 1);
        if (fires)
        {
            Assert.Equal(120, findings[0].Evidence["cheapestFreeSourceRouteCost"]);
        }
    }

    /// <summary>Verifies that a route is long in path cost and that a much cheaper own power station is named.</summary>
    [Fact]
    public void RouteNamesACheaperPowerStation()
    {
        Guid extractor = Guid.NewGuid();
        Guid far = Guid.NewGuid();
        Guid near = Guid.NewGuid();
        var tanker = new TankerSample(Guid.NewGuid(), TankerState.TravellingToPowerStation, 400, extractor, far, far,
            TankerControlMode.Automatic, new Point(20, 20));
        for (int tick = 0; tick <= _fixture.LastTick; tick += 200)
        {
            _fixture.Samples[tick] = RecordingFixture.Sample(tankers: [tanker],
                extractors: [RecordingFixture.Extractor(extractor, new Point(30, 30))],
                stations:
                [
                    new OilBuildingSample(far, RecordingFixture.PowerStationId, new Point(5, 5), StructureState.Operational, 0, false),
                    new OilBuildingSample(near, RecordingFixture.PowerStationId, new Point(28, 28), StructureState.Operational, 0, false),
                ]);
        }

        _fixture.Events.Add(RouteCosts(100, null,
            ("powerStation", far, [(new Point(30, 30), 360, extractor)]),
            ("powerStation", near, [(new Point(30, 30), 40, extractor)])));

        TriggerFinding finding = Assert.Single(Findings("Route"));
        Assert.Contains("another own power station is reachable for cost 40", finding.Summary);
    }

    /// <summary>Verifies that the source behind an order is compared with the source actually chosen.</summary>
    /// <param name="sameSource">Whether the deployment chooses the ordered source.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ManagerDisagreementComparesReasonAndChoice(bool sameSource)
    {
        var ordered = Guid.NewGuid();
        _fixture.AddEmptySamples();
        _fixture.AiLines.Add(new AiDecisionLine(100, 1, "SupplyManager", "RequestProduction", "expand", Guid.NewGuid(),
            null, new Dictionary<string, object?>
            {
                ["expansionSourceId"] = ordered,
                ["expansionSource"] = new Point(9, 9),
                ["expansionTankerRouteCost"] = 148,
            }));
        _fixture.AiLines.Add(new AiDecisionLine(300, 1, "OilExtractorDeployment", "SelectOilSource", "ranked",
            Guid.NewGuid(), sameSource ? ordered : Guid.NewGuid(), new Dictionary<string, object?>
            {
                ["tile"] = new Point(40, 6),
                ["tankerRouteCost"] = 574,
            }));

        Assert.Equal(!sameSource, Findings("ManagerDisagreement").Any());
    }

    /// <summary>Verifies that checks without data or implementation explain why they did not run.</summary>
    [Fact]
    public void ChecksThatCannotRunExplainWhy()
    {
        _fixture.AddEmptySamples();

        PlayerReview review = Assert.Single(Evaluate().Players);

        CheckResult outcome = review.Checks.Single(check => check.Check == "Outcome");
        Assert.False(outcome.Assessed);
        Assert.Equal("no reference victory time is configured", outcome.NotAssessedReason);
        Assert.False(review.Checks.Single(check => check.Check == "ManagerDisagreement").Assessed);
        Assert.Equal(TriggerEvaluator.CheckNames.Count, review.Checks.Count);
    }

    /// <summary>Verifies that a thresholds file overrides only the values it names.</summary>
    [Fact]
    public void ThresholdsFileOverridesNamedValues()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """{ "idleSourceTicks": 1200, "referenceVictoryTicks": 30000 }""");

            ReviewThresholds thresholds = ReviewThresholds.Load(path);

            Assert.Equal(1200, thresholds.IdleSourceTicks);
            Assert.Equal(30000, thresholds.ReferenceVictoryTicks);
            Assert.Equal(ReviewThresholds.Default.FirstIncomeBuildTimeFactor, thresholds.FirstIncomeBuildTimeFactor);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Creates a route cost measurement.</summary>
    /// <param name="tick">The tick of the measurement.</param>
    /// <param name="extractorId">The extractor that appeared, or <see langword="null"/> for a new power station.</param>
    /// <param name="origins">The origins with their sources as tile, cost, and occupying extractor.</param>
    /// <returns>The event.</returns>
    private static OilRouteCostsEvent RouteCosts(int tick, Guid? extractorId,
        params (string Kind, Guid? StationId, (Point Tile, int Cost, Guid? Extractor)[] Sources)[] origins) =>
        new(tick, 1, extractorId is null ? "powerStationOperational" : "extractorPlaced", extractorId, 10,
            origins.Select(origin => new OilRouteOrigin(origin.StationId, origin.Kind, new Point(5, 5), origin.Sources
                .Select(source => new OilSourceCost(PatchId(source.Tile), source.Tile, source.Cost, source.Extractor))
                .ToArray())).ToArray());

    /// <summary>Creates a stable oil source identifier from its tile.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>The identifier.</returns>
    private static Guid PatchId(Point tile) => new(tile.X * 1000 + tile.Y, 0, 0, new byte[8]);

    /// <summary>Evaluates the fixture recording.</summary>
    /// <returns>The review.</returns>
    private ReviewReport Evaluate() => TriggerEvaluator.Evaluate(_fixture.Load(), ReviewThresholds.Default);

    /// <summary>Evaluates the fixture and returns the findings of one check.</summary>
    /// <param name="check">The check name.</param>
    /// <returns>The findings.</returns>
    private TriggerFinding[] Findings(string check) =>
        Evaluate().Players.Single().Findings.Where(finding => finding.Check == check).ToArray();
}
