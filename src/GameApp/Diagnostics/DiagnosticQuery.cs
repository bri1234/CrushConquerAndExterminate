/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameApp.Diagnostics;

/// <summary>Describes one validated read request to execute between simulation updates.</summary>
internal sealed record DiagnosticQuery(string Kind, int? PlayerId = null, bool Omniscient = false,
    Guid? EntityId = null, Guid? MatchId = null);

/// <summary>Contains a detached response and its HTTP status.</summary>
internal sealed record DiagnosticResponse(int Status, object Data)
{
    /// <summary>Creates a machine-readable diagnostic error.</summary>
    internal static DiagnosticResponse Error(int status, string error) => new(status, new { Error = error });
}
