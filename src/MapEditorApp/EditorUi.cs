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

using System.Numerics;
using GameToolsUi;
using ImGuiNET;
using GameCoreLib.LevelFiles;
using GameCoreLib.Map;
using GameCoreLib.Render;

namespace MapEditorApp;

/// <summary>
/// Defines and draws the map editor's immediate-mode user interface.
/// </summary>
/// <param name="exit">The action invoked when the user chooses to exit the application.</param>
/// <param name="loadMap">The action invoked to load a KKND map container.</param>
/// <param name="saveMap">The action invoked to save the current map.</param>
internal sealed class EditorUi(Action exit, Action<string> loadMap, Action<string> saveMap)
{
    private const float ToolbarHeight = 48f;
    private const float StatusBarHeight = 28f;
    private const float ToolsWidth = 230f;
    private const float PropertiesWidth = 290f;

    private readonly Action _exit = exit;
    private readonly Action<string> _loadMap = loadMap;
    private readonly Action<string> _saveMap = saveMap;
    private readonly ImGuiFileDialog _fileDialog = new();
    private readonly RecentFileStore _recentFiles = new();
    private readonly EditorMapViewport _mapViewport = new();
    private EditorTool _selectedTool = EditorTool.Select;
    /// <summary>Local style preview. Saving a map leaves its authored artwork intact.</summary>
    internal TerrainStyle TerrainStyle { get; private set; }

    private bool _showGrid = true;
    private bool _showTerrainLayer = true;
    private bool _showOverlayLayer = true;
    private bool _showEntities = true;
    private bool _showTerrainAttributeLayer;
    private bool _showStartPositions = true;
    private string? _loadedMapPath;
    private string? _statusError;
    private GameLevel? _level;

    /// <summary>
    /// Gets the current map camera position in world pixels.
    /// </summary>
    internal Vector2 CameraPosition => _mapViewport.CameraPosition;

    /// <summary>
    /// Gets the current map canvas size in screen pixels.
    /// </summary>
    internal Vector2 MapViewSize => _mapViewport.ViewSize;

    /// <summary>
    /// Gets the current map zoom factor.
    /// </summary>
    internal float Zoom => _mapViewport.Zoom;

    /// <summary>
    /// Gets whether the terrain layer is visible in the map view.
    /// </summary>
    internal bool ShowTerrainLayer => _showTerrainLayer;

    /// <summary>
    /// Gets whether the overlay layer is visible in the map view.
    /// </summary>
    internal bool ShowOverlayLayer => _showOverlayLayer;

    /// <summary>
    /// Gets whether gameplay entities are visible in the map view.
    /// </summary>
    internal bool ShowEntities => _showEntities;

    /// <summary>
    /// Gets whether terrain attribute icons are visible in the map view.
    /// </summary>
    internal bool ShowTerrainAttributeLayer => _showTerrainAttributeLayer;

    /// <summary>
    /// Updates the UI after a level was loaded successfully.
    /// </summary>
    /// <param name="filePath">The path of the loaded map container.</param>
    /// <param name="level">The imported level data.</param>
    internal void SetLoadedLevel(string filePath, GameLevel level)
    {
        _loadedMapPath = filePath;
        _level = level;
        _mapViewport.ResetCamera();
        _statusError = null;
        _recentFiles.Add(filePath);
    }

    /// <summary>
    /// Updates the path displayed after the map was saved under a new name.
    /// </summary>
    /// <param name="filePath">The destination path used to save the map.</param>
    internal void SetSavedMapPath(string filePath)
    {
        _loadedMapPath = filePath;
        _statusError = null;
        _recentFiles.Add(filePath);
    }

    /// <summary>
    /// Sets the ImGui texture identifier used by the map canvas.
    /// </summary>
    /// <param name="textureId">The registered map render-target identifier.</param>
    internal void SetMapTexture(nint textureId)
    {
        _mapViewport.SetTexture(textureId);
    }

    /// <summary>
    /// Draws all editor panels for the current ImGui frame.
    /// </summary>
    public void Draw()
    {
        DrawMainMenu();
        _fileDialog.Draw();

        var viewport = ImGui.GetMainViewport();
        var workPosition = viewport.WorkPos;
        var workSize = viewport.WorkSize;

        DrawToolbar(workPosition, workSize);

        var contentTop = workPosition.Y + ToolbarHeight;
        var contentHeight = Math.Max(1f, workSize.Y - ToolbarHeight - StatusBarHeight);

        DrawTools(new Vector2(workPosition.X, contentTop), new Vector2(ToolsWidth, contentHeight));
        DrawProperties(
            new Vector2(workPosition.X + workSize.X - PropertiesWidth, contentTop),
            new Vector2(PropertiesWidth, contentHeight));
        DrawMapView(
            new Vector2(workPosition.X + ToolsWidth, contentTop),
            new Vector2(Math.Max(1f, workSize.X - ToolsWidth - PropertiesWidth), contentHeight));
        DrawStatusBar(
            new Vector2(workPosition.X, workPosition.Y + workSize.Y - StatusBarHeight),
            new Vector2(workSize.X, StatusBarHeight));
    }

    /// <summary>
    /// Draws the application's main menu bar and its commands.
    /// </summary>
    private void DrawMainMenu()
    {
        if (!ImGui.BeginMainMenuBar())
        {
            return;
        }

        if (ImGui.BeginMenu("File"))
        {
            ImGui.MenuItem("New Map", "Ctrl+N");
            if (ImGui.MenuItem("Open Map ...", "Ctrl+O"))
            {
                OpenMapDialog();
            }
            DrawRecentFilesMenu();
            if (ImGui.MenuItem("Save Map As ...", "Ctrl+S", false, _level is not null))
            {
                OpenSaveDialog();
            }
            ImGui.Separator();
            if (ImGui.MenuItem("Exit"))
            {
                _exit();
            }

            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Edit"))
        {
            ImGui.MenuItem("Undo", "Ctrl+Z", false, false);
            ImGui.MenuItem("Redo", "Ctrl+Y", false, false);
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("View"))
        {
            ImGui.MenuItem("Show Grid", string.Empty, ref _showGrid);
            if (ImGui.BeginMenu("Terrain Style"))
            {
                foreach (var style in Enum.GetValues<TerrainStyle>())
                {
                    if (ImGui.MenuItem(style.Label(), string.Empty, style == TerrainStyle))
                    {
                        TerrainStyle = style;
                    }
                }

                ImGui.EndMenu();
            }
            ImGui.EndMenu();
        }

        ImGui.EndMainMenuBar();

        if (ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.O))
        {
            OpenMapDialog();
        }
        if (ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.S) && _level is not null)
        {
            OpenSaveDialog();
        }
    }

    /// <summary>
    /// Draws the submenu containing recently opened or saved map files.
    /// </summary>
    private void DrawRecentFilesMenu()
    {
        if (!ImGui.BeginMenu("Recent Files", _recentFiles.Paths.Count > 0))
        {
            return;
        }

        foreach (string filePath in _recentFiles.Paths.ToArray())
        {
            bool exists = File.Exists(filePath);
            string fileName = Path.GetFileName(filePath);
            if (ImGui.MenuItem($"{fileName}##{filePath}", string.Empty, false, exists))
            {
                OpenRecentFile(filePath);
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                ImGui.SetTooltip(exists ? filePath : $"{filePath}\nFile not found");
            }
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Clear Recent Files"))
        {
            _recentFiles.Clear();
        }

        ImGui.EndMenu();
    }

    /// <summary>
    /// Loads a map selected from the recent-files menu and reports errors in the status bar.
    /// </summary>
    /// <param name="filePath">The absolute map file path to load.</param>
    private void OpenRecentFile(string filePath)
    {
        try
        {
            _loadMap(filePath);
        }
        catch (Exception exception)
        {
            _statusError = exception.Message;
        }
    }

    /// <summary>
    /// Opens the file dialog in open mode and loads the selected map.
    /// </summary>
    private void OpenMapDialog() => _fileDialog.Open(
        FileDialogMode.Open,
        _loadedMapPath ?? Environment.CurrentDirectory,
        _loadMap);

    /// <summary>
    /// Opens the file dialog in save mode and saves the map to the selected path.
    /// </summary>
    private void OpenSaveDialog() => _fileDialog.Open(
        FileDialogMode.Save,
        GetSaveDialogInitialPath(),
        _saveMap,
        GameLevelFileFormat.FileExtension);

    /// <summary>
    /// Gets the initial Save As path with the native CCE file extension.
    /// </summary>
    /// <returns>The suggested CCE path or the current directory when no map is loaded.</returns>
    private string GetSaveDialogInitialPath() => _loadedMapPath is null
        ? Environment.CurrentDirectory
        : Path.ChangeExtension(_loadedMapPath, GameLevelFileFormat.FileExtension);

    /// <summary>
    /// Draws the horizontal toolbar containing editor tools and zoom controls.
    /// </summary>
    /// <param name="position">The upper-left position of the available viewport.</param>
    /// <param name="workSize">The size of the available viewport.</param>
    private void DrawToolbar(Vector2 position, Vector2 workSize)
    {
        BeginFixedWindow(
            "##Toolbar",
            position,
            new Vector2(workSize.X, ToolbarHeight),
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar);

        ToolButton("Select", EditorTool.Select);
        ImGui.SameLine();
        ToolButton("Terrain", EditorTool.Terrain);
        ImGui.SameLine();
        ToolButton("Unit", EditorTool.Unit);
        ImGui.SameLine();
        ToolButton("Trigger", EditorTool.Trigger);
        ImGui.SameLine();
        ImGui.Dummy(new Vector2(16f, 0f));
        ImGui.SameLine();
        ImGui.TextDisabled("Zoom");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(150f);
        float zoom = _mapViewport.Zoom;
        if (ImGui.SliderFloat("##Zoom", ref zoom, 0.25f, 4f, "%.2fx", ImGuiSliderFlags.Logarithmic))
        {
            _mapViewport.SetZoom(zoom);
        }

        ImGui.End();
    }

    /// <summary>
    /// Draws the tool and layer selection panel.
    /// </summary>
    /// <param name="position">The upper-left position of the panel.</param>
    /// <param name="size">The size of the panel.</param>
    private void DrawTools(Vector2 position, Vector2 size)
    {
        BeginFixedWindow("Tools", position, size);

        ImGui.Text("Tool");
        ImGui.Separator();
        ToolSelectable("Select", EditorTool.Select);
        ToolSelectable("Paint Terrain", EditorTool.Terrain);
        ToolSelectable("Place Unit", EditorTool.Unit);
        ToolSelectable("Edit Triggers", EditorTool.Trigger);

        ImGui.Spacing();
        ImGui.Text("Layers");
        ImGui.Separator();
        ImGui.Selectable("Terrain", true);
        ImGui.Selectable("Objects");
        ImGui.Selectable("Trigger");

        ImGui.End();
    }

    /// <summary>
    /// Draws the map and selection properties panel.
    /// </summary>
    /// <param name="position">The upper-left position of the panel.</param>
    /// <param name="size">The size of the panel.</param>
    private void DrawProperties(Vector2 position, Vector2 size)
    {
        BeginFixedWindow("Properties", position, size);

        ImGui.TextDisabled("Nothing selected");
        ImGui.Spacing();
        ImGui.SeparatorText("Map");
        ImGui.LabelText("Name", _loadedMapPath is null ? "No map" : Path.GetFileName(_loadedMapPath));
        ImGui.LabelText(
            "Size",
            _level is null ? "-" : $"{_level.Map.WidthInTiles} x {_level.Map.HeightInTiles} tiles");
        ImGui.LabelText("Players", _level?.StartPositions.Count.ToString() ?? "-");

        ImGui.Spacing();
        ImGui.SeparatorText("View");
        ImGui.Checkbox("Show Grid", ref _showGrid);
        ImGui.Checkbox("Show Terrain Layer", ref _showTerrainLayer);
        ImGui.Checkbox("Show Overlay Layer", ref _showOverlayLayer);
        ImGui.Checkbox("Show Entities", ref _showEntities);
        ImGui.Checkbox("Show Terrain Attributes", ref _showTerrainAttributeLayer);
        ImGui.Checkbox("Show Start Positions", ref _showStartPositions);

        ImGui.End();
    }

    /// <summary>
    /// Draws the central map canvas and its optional grid.
    /// </summary>
    /// <param name="position">The upper-left position of the map view.</param>
    /// <param name="size">The size of the map view.</param>
    private void DrawMapView(Vector2 position, Vector2 size)
    {
        _mapViewport.Draw(_level, _showGrid, _showStartPositions, position, size);
    }


    /// <summary>
    /// Draws the status bar at the bottom of the editor window.
    /// </summary>
    /// <param name="position">The upper-left position of the status bar.</param>
    /// <param name="size">The size of the status bar.</param>
    private void DrawStatusBar(Vector2 position, Vector2 size)
    {
        BeginFixedWindow(
            "##StatusBar",
            position,
            size,
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar);

        if (_statusError is null)
        {
            ImGui.Text(_level is null ? "Ready" : "Map loaded");
        }
        else
        {
            ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), _statusError);
        }

        ImGui.SameLine();
        ImGui.TextDisabled(
            $"|  Tool: {ToolName(_selectedTool)}  |  Map: " +
            (_loadedMapPath is null ? "none" : Path.GetFileName(_loadedMapPath)));

        ImGui.End();
    }


    /// <summary>
    /// Draws a toolbar button and marks it as active when its tool is selected.
    /// </summary>
    /// <param name="label">The text displayed on the button.</param>
    /// <param name="tool">The editor tool selected by the button.</param>
    private void ToolButton(string label, EditorTool tool)
    {
        var isSelected = _selectedTool == tool;

        if (isSelected)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive]);
        }

        if (ImGui.Button(label))
        {
            _selectedTool = tool;
        }

        if (isSelected)
        {
            ImGui.PopStyleColor();
        }
    }

    /// <summary>
    /// Draws a selectable tool entry in the tools panel.
    /// </summary>
    /// <param name="label">The text displayed for the entry.</param>
    /// <param name="tool">The editor tool selected by the entry.</param>
    private void ToolSelectable(string label, EditorTool tool)
    {
        if (ImGui.Selectable(label, _selectedTool == tool))
        {
            _selectedTool = tool;
        }
    }

    /// <summary>
    /// Begins a fixed-position editor window with the common window flags applied.
    /// </summary>
    /// <param name="title">The visible title or internal identifier of the window.</param>
    /// <param name="position">The upper-left position of the window.</param>
    /// <param name="size">The size of the window.</param>
    /// <param name="additionalFlags">Additional ImGui window flags to apply.</param>
    private static void BeginFixedWindow(
        string title,
        Vector2 position,
        Vector2 size,
        ImGuiWindowFlags additionalFlags = ImGuiWindowFlags.None)
    {
        ImGui.SetNextWindowPos(position);
        ImGui.SetNextWindowSize(size);
        ImGui.Begin(
            title,
            ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoResize |
            ImGuiWindowFlags.NoCollapse |
            ImGuiWindowFlags.NoSavedSettings |
            additionalFlags);
    }

    /// <summary>
    /// Gets the display name of an editor tool.
    /// </summary>
    /// <param name="tool">The editor tool whose name is requested.</param>
    /// <returns>The English display name of the tool.</returns>
    private static string ToolName(EditorTool tool) => tool switch
    {
        EditorTool.Select => "Select",
        EditorTool.Terrain => "Terrain",
        EditorTool.Unit => "Unit",
        EditorTool.Trigger => "Trigger",
        _ => tool.ToString(),
    };

    /// <summary>
    /// Identifies the tools currently exposed by the basic editor UI.
    /// </summary>
    private enum EditorTool
    {
        /// <summary>Selects existing map elements.</summary>
        Select,

        /// <summary>Paints terrain tiles.</summary>
        Terrain,

        /// <summary>Places units on the map.</summary>
        Unit,

        /// <summary>Creates or edits map triggers.</summary>
        Trigger,
    }
}
