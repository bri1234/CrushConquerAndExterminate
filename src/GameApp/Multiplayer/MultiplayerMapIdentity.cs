/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

namespace GameApp.Multiplayer;

/// <summary>
/// Identifies one multiplayer map by its selection name and serialized level content.
/// </summary>
/// <param name="Name">The case-normalized selection name.</param>
/// <param name="Fingerprint">The stable fingerprint of the logical CCE map contents.</param>
internal readonly record struct MultiplayerMapIdentity(string Name, ulong Fingerprint);
