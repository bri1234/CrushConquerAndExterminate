/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Headless;

/// <summary>Describes one recoverable computer-player failure retained by a headless match.</summary>
/// <param name="PlayerId">The slot whose computer player failed.</param>
/// <param name="Tick">The host tick for which the player was deciding.</param>
/// <param name="ExceptionType">The implementation exception's stable type name.</param>
/// <param name="Message">The implementation exception's message.</param>
/// <param name="ConsecutiveFailureCount">The number of consecutive failed decisions.</param>
/// <param name="IsDisabled">Whether this failure disabled the computer player.</param>
public sealed record HeadlessAiFailure(
    int PlayerId,
    int Tick,
    string ExceptionType,
    string Message,
    int ConsecutiveFailureCount,
    bool IsDisabled);
