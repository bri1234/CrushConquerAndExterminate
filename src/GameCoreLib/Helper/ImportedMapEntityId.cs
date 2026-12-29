/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace GameCoreLib.Helper;

/// <summary>Creates stable identifiers for entities imported or generated from one map.</summary>
/// <remarks>
/// Shared by asset import and map generation so both use the same deterministic identity scheme.
/// </remarks>
internal static class ImportedMapEntityId
{
    /// <summary>
    /// Derives one identifier from stable source-map and entity data.
    /// </summary>
    /// <param name="sourceKey">The stable source-map key.</param>
    /// <param name="kind">The entity kind.</param>
    /// <param name="column">The entity anchor column.</param>
    /// <param name="row">The entity anchor row.</param>
    /// <param name="spriteId">The stable sprite identifier.</param>
    /// <param name="sequence">A stable sequence distinguishing otherwise identical entities.</param>
    /// <returns>A reproducible non-empty identifier.</returns>
    internal static Guid Create(
        string sourceKey,
        string kind,
        int column,
        int row,
        int spriteId,
        int sequence = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        string value = string.Create(
            CultureInfo.InvariantCulture,
            $"{sourceKey.ToUpperInvariant()}|{kind}|{column}|{row}|{spriteId}|{sequence}");
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(value), hash);
        var id = new Guid(hash[..16]);
        if (id == Guid.Empty)
        {
            hash[0] = 1;
            id = new Guid(hash[..16]);
        }

        return id;
    }
}
