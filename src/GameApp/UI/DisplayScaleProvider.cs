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
using Microsoft.Xna.Framework;

namespace GameApp.UI;

/// <summary>
/// Resolves the effective DPI scale of the monitor containing the game window.
/// </summary>
internal static class DisplayScaleProvider
{
    private const float DefaultDpi = 96f;
    private const uint MonitorDefaultToNearest = 2;

    /// <summary>
    /// Gets the effective display scale for the monitor containing the window center.
    /// </summary>
    /// <param name="window">The game window whose current monitor is inspected.</param>
    /// <returns>The effective DPI divided by 96, or one when it cannot be resolved.</returns>
    internal static float GetScale(GameWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!OperatingSystem.IsWindows())
        {
            return 1f;
        }

        try
        {
            Point windowPosition = window.Position;
            Rectangle clientBounds = window.ClientBounds;
            var center = new NativePoint(
                windowPosition.X + clientBounds.Width / 2,
                windowPosition.Y + clientBounds.Height / 2);
            nint monitor = MonitorFromPoint(center, MonitorDefaultToNearest);
            if (monitor == 0 ||
                GetDpiForMonitor(monitor, MonitorDpiType.Effective, out uint dpiX, out _) < 0 ||
                dpiX == 0)
            {
                return 1f;
            }

            return GetScaleFromDpi(dpiX);
        }
        catch (DllNotFoundException)
        {
            return 1f;
        }
        catch (EntryPointNotFoundException)
        {
            return 1f;
        }
    }

    /// <summary>
    /// Converts an effective Windows DPI value to a scale relative to 96 DPI.
    /// </summary>
    /// <param name="dpi">The positive effective DPI.</param>
    /// <returns>The corresponding display scale.</returns>
    internal static float GetScaleFromDpi(uint dpi)
    {
        ArgumentOutOfRangeException.ThrowIfZero(dpi);
        return dpi / DefaultDpi;
    }

    /// <summary>
    /// Gets the monitor nearest to one screen-space point.
    /// </summary>
    /// <param name="point">The screen-space point.</param>
    /// <param name="flags">The monitor selection behavior.</param>
    /// <returns>The selected monitor handle.</returns>
    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(NativePoint point, uint flags);

    /// <summary>
    /// Gets the effective DPI reported for one monitor.
    /// </summary>
    /// <param name="monitor">The monitor handle.</param>
    /// <param name="dpiType">The requested kind of DPI.</param>
    /// <param name="dpiX">Receives the horizontal DPI.</param>
    /// <param name="dpiY">Receives the vertical DPI.</param>
    /// <returns>An HRESULT indicating success or failure.</returns>
    [DllImport("Shcore.dll")]
    private static extern int GetDpiForMonitor(
        nint monitor,
        MonitorDpiType dpiType,
        out uint dpiX,
        out uint dpiY);

    /// <summary>
    /// Identifies the kind of monitor DPI requested from Windows.
    /// </summary>
    private enum MonitorDpiType
    {
        Effective = 0,
    }

    /// <summary>
    /// Represents a point passed to a native Windows monitor API.
    /// </summary>
    /// <param name="X">The horizontal screen coordinate.</param>
    /// <param name="Y">The vertical screen coordinate.</param>
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativePoint(int X, int Y);
}
