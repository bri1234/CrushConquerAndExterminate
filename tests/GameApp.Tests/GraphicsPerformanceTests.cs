using GameApp.Application;
using GameApp.UI;
using GameCoreLib.Render;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>Exercises the timing decisions without a GPU, a live game or wall-clock sleeps.</summary>
public sealed class GraphicsPerformanceTests
{
    /// <summary>Checks native output, exact thirds, odd window dimensions and minimized windows.</summary>
    [Theory]
    [InlineData(3840, 2160, 0.5f, 1920, 1080)]
    [InlineData(3456, 2001, 2f / 3f, 2304, 1334)]
    [InlineData(3456, 2001, 0.75f, 2592, 1501)]
    [InlineData(3456, 2001, 0.85f, 2938, 1701)]
    [InlineData(3456, 2001, 1f, 3456, 2001)]
    [InlineData(1, 0, 0.5f, 1, 1)]
    public void WorldSizeTracksTheWindow(int width, int height, float scale, int expectedWidth, int expectedHeight)
    {
        var size = WorldRenderTarget.Size(new(width, height), scale);
        Assert.Equal(expectedWidth, size.X);
        Assert.Equal(expectedHeight, size.Y);
    }

    /// <summary>Costs during warmup do not affect the highest sustainable preset.</summary>
    [Theory]
    [InlineData(16, 16, 16, "High")]
    [InlineData(16, 17, 18, "Medium")]
    [InlineData(16, 25, 30, "Low")]
    [InlineData(30, 40, 50, "Low")]
    public void ChoosesHighestStableQuality(int low, int medium, int high, string expected)
    {
        var test = new GraphicsBenchmark();
        RunPass(test, low);
        RunPass(test, medium);
        RunPass(test, high);

        Assert.True(test.Finished);
        Assert.Equal(1, test.Progress);
        Assert.Equal(expected, test.Recommendation.ToString());
    }

    /// <summary>Frequent hitches disqualify an otherwise fast pass.</summary>
    [Fact]
    public void ChecksPacingAsWellAsThroughput()
    {
        var test = new GraphicsBenchmark();
        RunPass(test, 16);
        RunPass(test, 16);
        test.Advance(TimeSpan.FromSeconds(1));
        for (int i = 0; i < 260; i++)
        {
            test.Advance(TimeSpan.FromMilliseconds(i % 10 == 0 ? 30 : 15));
        }

        Assert.True(test.Finished);
        Assert.True(test.FramesPerSecond[2] > 60);
        Assert.Equal(GraphicsQuality.Medium, test.Recommendation);
    }

    /// <summary>Simulates a long first draw followed by a fixed cadence.</summary>
    private static void RunPass(GraphicsBenchmark test, int milliseconds)
    {
        GraphicsQuality quality = test.Quality;
        test.Advance(TimeSpan.FromSeconds(2));
        for (int i = 0; i < 300 && !test.Finished && test.Quality == quality; i++)
        {
            test.Advance(TimeSpan.FromMilliseconds(milliseconds));
        }
    }

    /// <summary>Only sustained low throughput outside updates qualifies for advice.</summary>
    [Fact]
    public void RequiresFifteenConsecutiveSlowSecondsAndRespectsDismissal()
    {
        var monitor = new GraphicsPerformanceMonitor();
        Simulate(monitor, 14);
        Assert.False(monitor.Visible);
        monitor.Interrupt();
        Simulate(monitor, 14);
        Assert.False(monitor.Visible);
        Simulate(monitor, 1, 25);
        Simulate(monitor, 14);
        Assert.False(monitor.Visible);
        Simulate(monitor, 1);
        Assert.True(monitor.Visible);

        monitor.Dismiss();
        monitor.Interrupt();
        Simulate(monitor, 20);
        Assert.False(monitor.Visible);
    }

    /// <summary>Simulation load, normal cadence and singular stalls must not prompt the player.</summary>
    [Fact]
    public void IgnoresUpdateBoundFramesAndStalls()
    {
        var monitor = new GraphicsPerformanceMonitor();
        Simulate(monitor, 25, 40, 32);
        Simulate(monitor, 25, 25);
        Simulate(monitor, 14);
        monitor.Record(TimeSpan.FromSeconds(2), TimeSpan.Zero);
        Simulate(monitor, 2);
        Assert.False(monitor.Visible);
    }

    /// <summary>Feeds an exact number of seconds with intervals that divide a second evenly.</summary>
    private static void Simulate(GraphicsPerformanceMonitor monitor, int seconds, int frameMs = 40, int updateMs = 3)
    {
        for (int i = 0; i < seconds * 1000 / frameMs; i++)
        {
            monitor.Record(TimeSpan.FromMilliseconds(frameMs), TimeSpan.FromMilliseconds(updateMs));
        }
    }

    /// <summary>Checks that tests, preset changes and the three responses have distinct targets.</summary>
    [Theory]
    [InlineData(640, 360)]
    [InlineData(1280, 720)]
    [InlineData(2560, 1440)]
    public void ActionsFitAndDoNotOverlap(int width, int height)
    {
        var metrics = new UiMetrics(new Viewport(0, 0, width, height), 1.5f).FitMenu();
        var test = SettingsDialogRenderer.GetGraphicsTestBounds(metrics);
        var quality = SettingsDialogRenderer.GetGraphicsQualitySettingBounds(metrics);
        Assert.False(test.Intersects(quality));
        Assert.True(SettingsDialogRenderer.RowForValue(quality, metrics.Scale).Contains(test));

        var panel = GraphicsPerformanceOverlay.Panel(metrics);
        Assert.True(metrics.Viewport.Bounds.Contains(panel));
        Assert.True(panel.Contains(GraphicsPerformanceOverlay.CancelButton(metrics)));
        int right = panel.Left;
        foreach (var action in Enum.GetValues<GraphicsAdviceAction>())
        {
            var button = GraphicsPerformanceOverlay.Button(metrics, action);
            Assert.True(panel.Contains(button));
            Assert.True(button.Left >= right);
            right = button.Right;
        }
    }
}
