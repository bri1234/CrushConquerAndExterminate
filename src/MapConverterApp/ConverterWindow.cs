using GameAssetConversionLib;
using GameStorage;
using GameToolsUi;
using ImGuiNET;
using Microsoft.Xna.Framework;
using Vector2 = System.Numerics.Vector2;
using Vector4 = System.Numerics.Vector4;

namespace MapConverterApp;

/// <summary>Lets a player convert selected local layouts without starting the game.</summary>
internal sealed class ConverterWindow : Game
{
    private static readonly Vector4 Accent = new(0.45f, 0.87f, 0.77f, 1);
    private static readonly Vector4 Warning = new(1, 0.72f, 0.38f, 1);
    private readonly string _destination = Path.Combine(
        GameUserPaths.GetDefaultFilePath("maps"), GameUserPaths.LayoutsDirectory);
    private readonly ImGuiFileDialog _picker = new();
    private readonly List<MapRow> _maps = [];
    private readonly Queue<MapRow> _queue = new();
    private ImGuiRenderer _renderer = null!;
    private string _source = "";
    private string _message = "Select the folder containing LEVELS to find your maps.";
    private CancellationTokenSource? _cancellation;
    private Task? _conversion;
    private int _total;
    private int _written;

    /// <summary>Holds the user's selection and the last result for one level.</summary>
    private sealed class MapRow(string path, bool selected)
    {
        internal readonly string Path = path;
        internal bool Selected = selected;
        internal string? Error;
        internal bool Saved;
    }

    /// <summary>Creates a resizable desktop window with an optional initial source.</summary>
    internal ConverterWindow(string? installation)
    {
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 900,
            PreferredBackBufferHeight = 640
        };
        IsMouseVisible = true;
        Window.AllowUserResizing = true;
        Window.Title = "CCE Map Converter";
        if (installation is not null) Scan(installation);
    }

    /// <summary>Initializes the same UI renderer used by the map editor.</summary>
    protected override void LoadContent()
    {
        _renderer = new ImGuiRenderer(this);
        var style = ImGui.GetStyle();
        style.WindowPadding = new Vector2(18, 14);
        style.FramePadding = new Vector2(10, 6);
        style.ItemSpacing = new Vector2(10, 7);
        style.Colors[(int)ImGuiCol.Button] = new Vector4(0.09f, 0.34f, 0.34f, 1);
        style.Colors[(int)ImGuiCol.ButtonHovered] = new Vector4(0.12f, 0.46f, 0.43f, 1);
        style.Colors[(int)ImGuiCol.CheckMark] = Accent;
    }

    /// <summary>Lists local level files. Missions require new starts, so they are opt-in.</summary>
    private void Scan(string directory)
    {
        _maps.Clear();
        _source = directory;
        try
        {
            var source = Kknd2Installation.Resolve(directory);
            foreach (string path in source.MultiplayerLevelPaths)
                _maps.Add(new MapRow(path, true));
            foreach (string path in source.SingleplayerLevelPaths)
                _maps.Add(new MapRow(path, false));

            _message = $"{source.MultiplayerLevelPaths.Count} multiplayer maps and " +
                $"{source.SingleplayerLevelPaths.Count} missions found. Existing files are kept.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            _message = ex.Message;
        }
    }

    /// <summary>Draws the source, selection and progress without blocking the window during conversion.</summary>
    protected override void Draw(GameTime gameTime)
    {
        AdvanceConversion();
        GraphicsDevice.Clear(Color.Black);
        _renderer.BeginLayout(gameTime);
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(ImGui.GetIO().DisplaySize);
        ImGui.Begin("Map converter", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);

        ImGui.TextColored(Accent, "CCE   /   MAP CONVERTER");
        ImGui.TextWrapped("Convert terrain, starts, oil and bunkers from your local KKND2 installation. " +
            "CCE supplies the artwork. Suitable missions become skirmish maps with new starts.");
        ImGui.Separator();
        ImGui.BeginDisabled(_conversion is not null);
        if (ImGui.Button("Choose installation..."))
            _picker.Open(FileDialogMode.Directory, Directory.Exists(_source) ? _source :
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Scan);
        ImGui.SameLine();
        DrawWrappedText(_source.Length == 0 ? "No folder selected" : _source);
        DrawWrappedText($"Output: {_destination}");
        ImGui.Spacing();
        DrawList();
        ImGui.EndDisabled();
        DrawActions();
        _picker.Draw();
        ImGui.End();
        _renderer.EndLayout();
    }

    /// <summary>Displays paths and messages literally, including any percent signs.</summary>
    private static void DrawWrappedText(string text)
    {
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    /// <summary>Shows per-map output names and explains why an individual file was skipped.</summary>
    private void DrawList()
    {
        if (ImGui.Button("Multiplayer only"))
            foreach (var row in _maps) row.Selected = row.Path.EndsWith(".lpm", StringComparison.OrdinalIgnoreCase);
        ImGui.SameLine();
        if (ImGui.Button("All"))
            foreach (var row in _maps) row.Selected = true;
        ImGui.SameLine();
        if (ImGui.Button("None"))
            foreach (var row in _maps) row.Selected = false;
        ImGui.SameLine();
        ImGui.TextUnformatted($"{_maps.Count(row => row.Selected)} selected");

        float height = Math.Max(110, ImGui.GetContentRegionAvail().Y - 103);
        if (ImGui.BeginChild("Maps", new Vector2(0, height), ImGuiChildFlags.Borders))
        {
            if (_maps.Count == 0) ImGui.TextDisabled("No maps loaded");
            foreach (MapRow row in _maps)
            {
                ImGui.PushID(row.Path);
                ImGui.Checkbox(Path.GetFileName(row.Path), ref row.Selected);
                ImGui.SameLine(250);
                ImGui.TextUnformatted(MapConversion.OutputName(row.Path));
                ImGui.SameLine(530);
                if (row.Saved) ImGui.TextColored(Accent, "Saved");
                else if (row.Error is not null) ImGui.TextColored(Warning, "Skipped");
                else if (_queue.TryPeek(out var current) && current == row) ImGui.TextUnformatted("Converting...");
                else ImGui.TextUnformatted("");
                if (row.Error is not null) DrawWrappedText(row.Error);
                ImGui.PopID();
            }
        }
        ImGui.EndChild();
    }

    /// <summary>Starts a batch on request and offers cancellation while it runs.</summary>
    private void DrawActions()
    {
        if (_conversion is null)
        {
            ImGui.BeginDisabled(!_maps.Any(row => row.Selected));
            if (ImGui.Button("Convert selected maps", new Vector2(215, 34)))
            {
                foreach (MapRow row in _maps.Where(row => row.Selected))
                {
                    row.Error = null;
                    row.Saved = false;
                    _queue.Enqueue(row);
                }

                _total = _queue.Count;
                _written = 0;
                _cancellation = new CancellationTokenSource();
                AdvanceConversion();
            }
            ImGui.EndDisabled();
        }
        else
        {
            if (ImGui.Button("Cancel")) _cancellation!.Cancel();
            ImGui.SameLine();
            ImGui.ProgressBar((_total - _queue.Count) / (float)_total, new Vector2(-1, 25));
        }

        DrawWrappedText(_message);
    }

    /// <summary>Collects one result at a time on the UI thread, then starts the next conversion.</summary>
    private void AdvanceConversion()
    {
        if (_cancellation is null || _conversion is { IsCompleted: false }) return;
        if (_conversion is not null)
        {
            MapRow row = _queue.Dequeue();
            if (_conversion.IsCompletedSuccessfully)
            {
                row.Saved = true;
                row.Selected = false;
                _written++;
            }
            else if (_conversion.Exception is { } error)
            {
                row.Error = error.GetBaseException().Message;
            }
            _conversion = null;
        }

        CancellationToken token = _cancellation.Token;
        if (!token.IsCancellationRequested && _queue.TryPeek(out MapRow? next))
        {
            _message = $"Converting {_total - _queue.Count + 1} of {_total}   /   {Path.GetFileName(next.Path)}";
            _conversion = Task.Run(() => MapConversion.Convert(next.Path, _destination, token), token);
            return;
        }

        _message = (token.IsCancellationRequested ? "Cancelled. " : "") +
            $"Saved {_written} of {_total} layouts. Restart CCE to load the new maps.";
        _queue.Clear();
        _cancellation.Dispose();
        _cancellation = null;
    }

    /// <summary>Stops pending work and releases graphics resources before closing.</summary>
    protected override void UnloadContent()
    {
        _cancellation?.Cancel();
        if (_conversion is not null) Task.WaitAny(_conversion);
        _cancellation?.Dispose();
        _renderer.Dispose();
        base.UnloadContent();
    }
}
