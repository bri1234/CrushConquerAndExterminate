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

namespace GameCoreLib.Production;

/// <summary>
/// Reports product visibility separately from the ability to start it on a selected producer.
/// </summary>
/// <param name="IsVisible">Whether the sidebar may display the product.</param>
/// <param name="CanStart">Whether the requested producer can start it now.</param>
/// <param name="BlockReason">The first rule preventing visibility or execution.</param>
public readonly record struct ProductionAvailability(
    bool IsVisible,
    bool CanStart,
    ProductionBlockReason BlockReason);
