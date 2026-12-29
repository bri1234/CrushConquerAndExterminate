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

using System.Runtime.InteropServices;

namespace GameApp.UI;

/// <summary>
/// Provides UTF-8 text clipboard access through MonoGame DesktopGL's bundled SDL2 runtime.
/// </summary>
internal static class SdlTextClipboard
{
    private const string WindowsLibrary = "SDL2.dll";
    private const string LinuxLibrary = "libSDL2-2.0.so.0";
    private const string MacOsLibrary = "libSDL2-2.0.0.dylib";

    /// <summary>Reads the current text from the operating system clipboard.</summary>
    /// <returns>The clipboard text, or an empty string when it contains no text.</returns>
    internal static string GetText()
    {
        nint pointer = GetClipboardText();
        if (pointer == nint.Zero)
        {
            throw new InvalidOperationException("SDL could not read the clipboard text.");
        }

        try
        {
            return Marshal.PtrToStringUTF8(pointer) ?? string.Empty;
        }
        finally
        {
            Free(pointer);
        }
    }

    /// <summary>Writes UTF-8 text to the operating system clipboard.</summary>
    /// <param name="text">The text to write.</param>
    internal static void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (SetClipboardText(text) < 0)
        {
            throw new InvalidOperationException("SDL could not write the clipboard text.");
        }
    }

    /// <summary>Calls the platform-specific SDL clipboard read function.</summary>
    /// <returns>A pointer to SDL-owned UTF-8 text.</returns>
    private static nint GetClipboardText()
    {
        if (OperatingSystem.IsWindows())
        {
            return GetClipboardTextWindows();
        }

        if (OperatingSystem.IsLinux())
        {
            return GetClipboardTextLinux();
        }

        if (OperatingSystem.IsMacOS())
        {
            return GetClipboardTextMacOs();
        }

        throw new PlatformNotSupportedException("Clipboard access is not supported on this platform.");
    }

    /// <summary>Calls the platform-specific SDL clipboard write function.</summary>
    /// <param name="text">The UTF-8 text to write.</param>
    /// <returns>Zero on success or a negative SDL error code.</returns>
    private static int SetClipboardText(string text)
    {
        if (OperatingSystem.IsWindows())
        {
            return SetClipboardTextWindows(text);
        }

        if (OperatingSystem.IsLinux())
        {
            return SetClipboardTextLinux(text);
        }

        if (OperatingSystem.IsMacOS())
        {
            return SetClipboardTextMacOs(text);
        }

        throw new PlatformNotSupportedException("Clipboard access is not supported on this platform.");
    }

    /// <summary>Releases clipboard text allocated by the platform-specific SDL runtime.</summary>
    /// <param name="pointer">The native allocation to release.</param>
    private static void Free(nint pointer)
    {
        if (OperatingSystem.IsWindows())
        {
            FreeWindows(pointer);
        }
        else if (OperatingSystem.IsLinux())
        {
            FreeLinux(pointer);
        }
        else if (OperatingSystem.IsMacOS())
        {
            FreeMacOs(pointer);
        }
    }

    /// <summary>Reads clipboard text through SDL2 on Windows.</summary>
    [DllImport(WindowsLibrary, EntryPoint = "SDL_GetClipboardText", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint GetClipboardTextWindows();

    /// <summary>Writes clipboard text through SDL2 on Windows.</summary>
    [DllImport(WindowsLibrary, EntryPoint = "SDL_SetClipboardText", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SetClipboardTextWindows(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string text);

    /// <summary>Releases SDL-owned memory on Windows.</summary>
    [DllImport(WindowsLibrary, EntryPoint = "SDL_free", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FreeWindows(nint pointer);

    /// <summary>Reads clipboard text through SDL2 on Linux.</summary>
    [DllImport(LinuxLibrary, EntryPoint = "SDL_GetClipboardText", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint GetClipboardTextLinux();

    /// <summary>Writes clipboard text through SDL2 on Linux.</summary>
    [DllImport(LinuxLibrary, EntryPoint = "SDL_SetClipboardText", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SetClipboardTextLinux(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string text);

    /// <summary>Releases SDL-owned memory on Linux.</summary>
    [DllImport(LinuxLibrary, EntryPoint = "SDL_free", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FreeLinux(nint pointer);

    /// <summary>Reads clipboard text through SDL2 on macOS.</summary>
    [DllImport(MacOsLibrary, EntryPoint = "SDL_GetClipboardText", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint GetClipboardTextMacOs();

    /// <summary>Writes clipboard text through SDL2 on macOS.</summary>
    [DllImport(MacOsLibrary, EntryPoint = "SDL_SetClipboardText", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SetClipboardTextMacOs(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string text);

    /// <summary>Releases SDL-owned memory on macOS.</summary>
    [DllImport(MacOsLibrary, EntryPoint = "SDL_free", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FreeMacOs(nint pointer);
}
