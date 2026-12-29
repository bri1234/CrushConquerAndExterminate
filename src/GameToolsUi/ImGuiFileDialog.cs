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
using ImGuiNET;

namespace GameToolsUi;

/// <summary>
/// Provides a small ImGui file picker for opening and saving files.
/// </summary>
internal sealed class ImGuiFileDialog
{
    private const string PopupId = "###FileDialog";
    private const int PathCapacity = 4096;

    private FileDialogMode _mode;
    private Action<string>? _accept;
    private string _currentDirectory = Environment.CurrentDirectory;
    private string _directoryInput = Environment.CurrentDirectory;
    private string _fileName = string.Empty;
    private string? _defaultExtension;
    private string? _error;
    private string? _overwritePath;
    private bool _openPopup;

    /// <summary>
    /// Opens the dialog and invokes the supplied action after a path was selected.
    /// </summary>
    /// <param name="mode">Whether the dialog opens or saves a file.</param>
    /// <param name="initialPath">The initial file or directory.</param>
    /// <param name="accept">The action that receives the selected absolute path.</param>
    /// <param name="defaultExtension">
    /// The extension appended to a name without an extension in save mode, or <see langword="null"/>.
    /// </param>
    internal void Open(
        FileDialogMode mode,
        string? initialPath,
        Action<string> accept,
        string? defaultExtension = null)
    {
        ArgumentNullException.ThrowIfNull(accept);

        if (defaultExtension is not null &&
            (defaultExtension.Length < 2 || defaultExtension[0] != '.'))
        {
            throw new ArgumentException(
                "The default extension must start with a period and contain at least one character.",
                nameof(defaultExtension));
        }

        _mode = mode;
        _accept = accept;
        _defaultExtension = defaultExtension;
        _error = null;
        _overwritePath = null;
        SetInitialPath(initialPath);
        _openPopup = true;
    }

    /// <summary>
    /// Draws the dialog when it is open.
    /// </summary>
    internal void Draw()
    {
        if (_openPopup)
        {
            ImGui.OpenPopup(PopupId);
            _openPopup = false;
        }

        string title = _mode switch
        {
            FileDialogMode.Open => "Open File",
            FileDialogMode.Directory => "Select Folder",
            _ => "Save File"
        };
        bool isOpen = true;
        ImGui.SetNextWindowSize(new Vector2(760f, 520f), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal($"{title}{PopupId}", ref isOpen))
        {
            if (!isOpen)
            {
                Close();
            }

            return;
        }

        DrawDirectoryBar();
        ImGui.Separator();
        DrawEntries();
        ImGui.Separator();
        if (_mode != FileDialogMode.Directory)
        {
            DrawFileName();
        }

        DrawError();
        DrawButtons();

        ImGui.EndPopup();

        if (!isOpen)
        {
            Close();
        }
    }

    /// <summary>
    /// Draws the controls used to move to the parent directory or enter a directory path directly.
    /// </summary>
    private void DrawDirectoryBar()
    {
        if (ImGui.Button("Up"))
        {
            DirectoryInfo? parent = Directory.GetParent(_currentDirectory);
            if (parent is not null)
            {
                ChangeDirectory(parent.FullName);
            }
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(-70f);
        bool submitted = ImGui.InputText(
            "##Directory",
            ref _directoryInput,
            PathCapacity,
            ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        if (ImGui.Button("Go") || submitted)
        {
            ChangeDirectory(_directoryInput);
        }
    }

    /// <summary>
    /// Draws the scrollable directory and file list for the current directory.
    /// </summary>
    /// <remarks>
    /// Double-clicking a directory opens it. Double-clicking a file accepts it immediately in open mode.
    /// </remarks>
    private void DrawEntries()
    {
        if (!ImGui.BeginChild("FileEntries", new Vector2(0f, -105f), ImGuiChildFlags.Borders))
        {
            ImGui.EndChild();
            return;
        }

        try
        {
            foreach (string directory in Directory.EnumerateDirectories(_currentDirectory)
                         .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                ImGui.PushID(directory);
                if (ImGui.Selectable(
                        $"[Folder] {Path.GetFileName(directory)}",
                        false,
                        ImGuiSelectableFlags.AllowDoubleClick) &&
                    ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    ChangeDirectory(directory);
                    ImGui.PopID();
                    break;
                }

                ImGui.PopID();
            }

            foreach (string file in (_mode == FileDialogMode.Directory ? Enumerable.Empty<string>() : Directory.EnumerateFiles(_currentDirectory))
                         .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(file);
                ImGui.PushID(file);
                if (ImGui.Selectable(
                        name,
                        string.Equals(_fileName, name, StringComparison.Ordinal),
                        ImGuiSelectableFlags.AllowDoubleClick))
                {
                    _fileName = name;
                    _error = null;
                    _overwritePath = null;

                    if (_mode == FileDialogMode.Open && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                    {
                        AcceptSelection();
                        ImGui.PopID();
                        break;
                    }
                }

                ImGui.PopID();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _error = exception.Message;
        }

        ImGui.EndChild();
    }

    /// <summary>
    /// Draws the editable field containing the selected or newly entered file name.
    /// </summary>
    private void DrawFileName()
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("File name");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputText("##FileName", ref _fileName, PathCapacity))
        {
            _error = null;
            _overwritePath = null;
        }
    }

    /// <summary>
    /// Draws the current validation or file-system error while reserving a line when no error exists.
    /// </summary>
    private void DrawError()
    {
        if (_error is null)
        {
            ImGui.Dummy(new Vector2(0f, ImGui.GetTextLineHeightWithSpacing()));
            return;
        }

        ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), _error);
    }

    /// <summary>
    /// Draws the mode-specific confirmation button and the cancel button.
    /// </summary>
    private void DrawButtons()
    {
        string acceptLabel = _mode switch
        {
            FileDialogMode.Open => "Open",
            FileDialogMode.Directory => "Select",
            _ => "Save"
        };
        bool canAccept = _mode == FileDialogMode.Directory || !string.IsNullOrWhiteSpace(_fileName);

        if (!canAccept)
        {
            ImGui.BeginDisabled();
        }

        if (ImGui.Button(acceptLabel, new Vector2(100f, 0f)))
        {
            AcceptSelection();
        }

        if (!canAccept)
        {
            ImGui.EndDisabled();
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel", new Vector2(100f, 0f)))
        {
            ImGui.CloseCurrentPopup();
            Close();
        }
    }

    /// <summary>
    /// Validates the selected path and passes it to the configured accept action.
    /// </summary>
    /// <remarks>
    /// In save mode, an existing file must be confirmed by pressing the save button a second time.
    /// Errors raised by validation or the accept action remain visible in the open dialog.
    /// </remarks>
    private void AcceptSelection()
    {
        try
        {
            string selectedPath = _mode == FileDialogMode.Directory ? _currentDirectory :
                Path.GetFullPath(Path.Combine(_currentDirectory, _fileName));
            if (_mode == FileDialogMode.Save &&
                _defaultExtension is not null &&
                string.IsNullOrEmpty(Path.GetExtension(selectedPath)))
            {
                selectedPath = Path.ChangeExtension(selectedPath, _defaultExtension);
                _fileName = Path.GetFileName(selectedPath);
            }

            if (_mode == FileDialogMode.Open && !File.Exists(selectedPath))
            {
                _error = "The selected file does not exist.";
                return;
            }

            if (_mode == FileDialogMode.Save && File.Exists(selectedPath) &&
                !string.Equals(_overwritePath, selectedPath, PathComparison))
            {
                _overwritePath = selectedPath;
                _error = "The file already exists. Click Save again to overwrite it.";
                return;
            }

            _accept!(selectedPath);
            ImGui.CloseCurrentPopup();
            Close();
        }
        catch (Exception exception)
        {
            _error = exception.Message;
        }
    }

    /// <summary>
    /// Changes the displayed directory after resolving and validating the supplied path.
    /// </summary>
    /// <param name="path">The absolute or relative directory path to display.</param>
    private void ChangeDirectory(string path)
    {
        try
        {
            string fullPath = Path.GetFullPath(path);
            if (!Directory.Exists(fullPath))
            {
                _error = "The directory does not exist.";
                return;
            }

            _currentDirectory = fullPath;
            _directoryInput = fullPath;
            _fileName = string.Empty;
            _error = null;
            _overwritePath = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _error = exception.Message;
        }
    }

    /// <summary>
    /// Initializes the current directory and file name from an optional file or directory path.
    /// </summary>
    /// <param name="initialPath">
    /// The initial file or directory path, or <see langword="null"/> to use the process working directory.
    /// </param>
    private void SetInitialPath(string? initialPath)
    {
        string path = string.IsNullOrWhiteSpace(initialPath)
            ? Environment.CurrentDirectory
            : Path.GetFullPath(initialPath);

        if (Directory.Exists(path))
        {
            _currentDirectory = path;
            _fileName = string.Empty;
        }
        else
        {
            _currentDirectory = Path.GetDirectoryName(path) ?? Environment.CurrentDirectory;
            _fileName = Path.GetFileName(path);
        }

        if (!Directory.Exists(_currentDirectory))
        {
            _currentDirectory = Environment.CurrentDirectory;
        }

        _directoryInput = _currentDirectory;
    }

    /// <summary>
    /// Clears the action and transient validation state when the dialog is closed.
    /// </summary>
    private void Close()
    {
        _accept = null;
        _defaultExtension = null;
        _error = null;
        _overwritePath = null;
    }

    /// <summary>
    /// Gets the platform-appropriate comparison used for absolute file paths.
    /// </summary>
    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;
}

/// <summary>
/// Identifies the operation performed by an <see cref="ImGuiFileDialog"/>.
/// </summary>
internal enum FileDialogMode
{
    /// <summary>Selects the current existing directory.</summary>
    Directory,
    /// <summary>Selects an existing file.</summary>
    Open,

    /// <summary>Selects a destination file and allows a new file name.</summary>
    Save,
}
