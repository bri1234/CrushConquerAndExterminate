using GameApp.Multiplayer;
using GameApp.Networking;
using GameApp.Sidebar;
using GameApp.UI;
using GameCoreLib.Multiplayer.Lobby;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>Checks that visible controls and their click routes agree.</summary>
public sealed class ControlDiscoveryTests
{
    private static readonly UiMetrics Metrics = new(new Viewport(0, 0, 1280, 720), 1f);

    /// <summary>The whole reference menu remains reachable after shrinking the window.</summary>
    [Theory]
    [InlineData(568, 320, 1f)]
    [InlineData(1280, 720, 1.5f)]
    [InlineData(1920, 1080, 1f)]
    public void MenusFitWithoutUpscaling(int width, int height, float dpi)
    {
        var metrics = new UiMetrics(new Viewport(0, 0, width, height), dpi).FitMenu();
        Assert.True(metrics.Scale <= dpi);
        Assert.True(metrics.Viewport.Bounds.Contains(IndustrialUiPrimitives.ScaleRectangle(
            metrics, new Rectangle(0, 0, 1280, 720))));
        Assert.True(metrics.Viewport.Bounds.Contains(LobbyMapPicker.Row(metrics, 29)));
    }

    /// <summary>Both ends of every displayed faction field hit the intended slot.</summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void FactionArrowsMatchRowsAndDirections(float scale)
    {
        var metrics = new UiMetrics(new Viewport(0, 0, 2560, 1440), scale);
        for (int slot = 1; slot <= 8; slot++)
        {
            Rectangle field = MultiplayerLobbyRenderer.FieldBounds(metrics, slot, MultiplayerLobbyField.Faction);
            var left = new Point(field.Left + 2, field.Center.Y);
            var right = new Point(field.Right - 2, field.Center.Y);
            foreach (Point point in new[] { left, field.Center, right })
            {
                Assert.Equal((slot, MultiplayerLobbyField.Faction),
                    MultiplayerLobbyRenderer.GetLobbyEditableCell(metrics.Viewport, point, scale));
                Assert.Equal(point == left ? -1 : 1, ChoiceField.Direction(field, point, false));
                Assert.Equal(-1, ChoiceField.Direction(field, point, true));
            }
        }
    }

    /// <summary>Values now respond to clicks in addition to the option labels.</summary>
    [Fact]
    public void EachOptionValueRoutesToItsOwnSetting()
    {
        foreach (var option in Enum.GetValues<MultiplayerMatchOption>())
        {
            Rectangle value = MultiplayerLobbyRenderer.ValueBounds(Metrics, option);
            Assert.True(MultiplayerLobbyRenderer.TryGetLobbyOption(Metrics, value.Center, out var actual));
            Assert.Equal(option, actual);
            Assert.True(value.Right < 1024);
        }
    }

    /// <summary>Checks the effective position mode and rejects edits on empty slots.</summary>
    [Fact]
    public void OnlyCustomPositionsExposeAnEditor()
    {
        using var session = MultiplayerSession.StartLocal("Test");
        var view = new MultiplayerLobbyView(session);
        Assert.True(view.CanEdit(1, MultiplayerLobbyField.Faction));
        Assert.False(view.CanEdit(1, MultiplayerLobbyField.StartPosition));
        session.ChangeMatchOption(MultiplayerMatchOption.StartPositions, 1);
        Assert.False(view.CanEdit(1, MultiplayerLobbyField.StartPosition));
        session.ChangeMatchOption(MultiplayerMatchOption.StartPositions, 1);
        Assert.True(view.CanEdit(1, MultiplayerLobbyField.StartPosition));
        Assert.False(view.CanEdit(8, MultiplayerLobbyField.StartPosition));
    }

    /// <summary>Preview, cancel, page navigation and validation leave only a chosen map applied.</summary>
    [Fact]
    public void MapPickerNavigatesBeyondBundledMaps()
    {
        string[] names = Enumerable.Range(1, 31).Select(i => $"Map {i}").ToArray();
        using var session = MultiplayerSession.StartLocal("Test", names);
        var picker = new LobbyMapPicker();
        picker.Open(names, names[0]);
        Assert.Null(picker.Click(Metrics, new Point(242, 580), names));
        Assert.True(picker.IsOpen);
        Point first = LobbyMapPicker.Row(Metrics, 0).Center;
        Assert.Equal(names[30], picker.HoveredMap(Metrics, first, names));
        Assert.Null(picker.HoveredMap(Metrics, LobbyMapPicker.Row(Metrics, 1).Center, names));
        Assert.True(picker.Close());
        Assert.Equal(names[0], session.MatchOptions.MapSelection);

        picker.Open(names, names[30]);
        string? chosen = picker.Click(Metrics, first, names);
        Assert.NotNull(chosen);
        Assert.False(picker.IsOpen);
        session.SelectLobbyMap(chosen);
        session.SelectLobbyMap("Unknown");
        Assert.Equal(names[30], session.MatchOptions.MapSelection);
    }

    /// <summary>Dragging past either end clamps the preview and preserves ten-percent steps.</summary>
    [Theory]
    [InlineData(-30, 0)]
    [InlineData(0, 0)]
    [InlineData(51, 50)]
    [InlineData(80, 80)]
    [InlineData(110, 100)]
    public void VolumeSliderUsesClampedSteps(int percent, int expected)
    {
        Rectangle track = SettingsDialogRenderer.SliderBounds(SettingsDialogRenderer.GetMusicVolumeSettingBounds(Metrics), 1);
        Assert.Equal(expected, SettingsDialogRenderer.SliderPercent(track, track.X + track.Width * percent / 100));
    }

    /// <summary>Secondary shortcuts disappear when moving to another icon.</summary>
    [Fact]
    public void ExtraHelpRequiresAStationaryPointer()
    {
        var tracker = new GameSidebarHoverTracker();
        var target = new GameSidebarHoverTarget(GameSidebarHoverTargetKind.Product, 1, Guid.Empty, "Tank", Rectangle.Empty);
        tracker.Update(target, TimeSpan.Zero);
        tracker.Update(target, GameSidebarHoverTracker.HoverDelay);
        Assert.False(tracker.ShowDetails);
        tracker.Update(target, TimeSpan.FromSeconds(1));
        Assert.True(tracker.ShowDetails);
        tracker.Update(target with { ItemId = 2 }, TimeSpan.Zero);
        Assert.False(tracker.ShowDetails);
    }

    /// <summary>The reference consumes outside clicks and closes without activating the underlying menu.</summary>
    [Fact]
    public void ControlsCaptureClicksUntilDismissed()
    {
        var dialog = new ControlsDialog { IsOpen = true };
        Assert.True(dialog.HandleClick(Metrics, Point.Zero));
        Assert.True(dialog.IsOpen);
        Assert.True(dialog.HandleClick(Metrics, new Point(640, 650)));
        Assert.False(dialog.IsOpen);
        Assert.False(dialog.HandleClick(Metrics, Point.Zero));
    }
}
