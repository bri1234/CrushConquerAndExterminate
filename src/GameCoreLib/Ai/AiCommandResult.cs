/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Ai;

/// <summary>
/// Identifies the outcome of submitting one command through the computer-player contract.
/// </summary>
public enum AiCommandStatus
{
    /// <summary>The command passed validation and was accepted by the command sink.</summary>
    Accepted,

    /// <summary>At least one, but not every, command of a group was accepted.</summary>
    PartiallyAccepted,

    /// <summary>The group request did not contain a command candidate.</summary>
    NoCommands,

    /// <summary>The decision has no command budget left.</summary>
    BudgetExhausted,

    /// <summary>The authoritative game rules rejected the command.</summary>
    RejectedByGameRules,

    /// <summary>The host command sink rejected a command which passed game-rule validation.</summary>
    RejectedByCommandSink,
}

/// <summary>
/// Contains the outcome and sequence number of one submitted computer-player command.
/// </summary>
public readonly struct AiCommandResult
{
    /// <summary>Gets the submission outcome.</summary>
    public AiCommandStatus Status
    {
        get;
    }

    /// <summary>
    /// Gets the consumed player-local sequence number, or <see langword="null"/> when the budget
    /// prevented submission.
    /// </summary>
    public uint? Sequence
    {
        get;
    }

    /// <summary>Gets whether the command was accepted.</summary>
    public bool Accepted => Status == AiCommandStatus.Accepted;

    /// <summary>Creates one immutable submission result.</summary>
    /// <param name="status">The submission outcome.</param>
    /// <param name="sequence">The consumed sequence number, when one was assigned.</param>
    internal AiCommandResult(AiCommandStatus status, uint? sequence)
    {
        Status = status;
        Sequence = sequence;
    }

    /// <summary>Converts a result to the acceptance flag used by older call sites.</summary>
    /// <param name="result">The command result.</param>
    public static implicit operator bool(AiCommandResult result) => result.Accepted;
}

/// <summary>
/// Contains the outcome of one member of a submitted group command.
/// </summary>
public readonly struct AiGroupCommandItemResult
{
    /// <summary>Gets the entity the command member addressed.</summary>
    public Guid EntityId
    {
        get;
    }

    /// <summary>
    /// Gets the consumed player-local sequence number, or <see langword="null"/> when no command
    /// could be formed for this entity.
    /// </summary>
    public uint? Sequence
    {
        get;
    }

    /// <summary>Gets the outcome of this member.</summary>
    public AiCommandStatus Status
    {
        get;
    }

    /// <summary>Gets whether this member was accepted.</summary>
    public bool Accepted => Status == AiCommandStatus.Accepted;

    /// <summary>Creates one immutable group-member result.</summary>
    /// <param name="entityId">The addressed entity.</param>
    /// <param name="sequence">The consumed sequence number, when one was assigned.</param>
    /// <param name="status">The member outcome.</param>
    internal AiGroupCommandItemResult(Guid entityId, uint? sequence, AiCommandStatus status)
    {
        EntityId = entityId;
        Sequence = sequence;
        Status = status;
    }
}

/// <summary>
/// Contains every accepted and rejected member of one budgeted group action.
/// </summary>
public sealed class AiGroupCommandResult
{
    /// <summary>Gets the aggregate group outcome.</summary>
    public AiCommandStatus Status
    {
        get;
    }

    /// <summary>Gets the member results in deterministic submission order.</summary>
    public IReadOnlyList<AiGroupCommandItemResult> Items
    {
        get;
    }

    /// <summary>Gets how many command members were accepted.</summary>
    public int AcceptedCount
    {
        get;
    }

    /// <summary>Gets how many command members were rejected.</summary>
    public int RejectedCount => Items.Count - AcceptedCount;

    /// <summary>Gets whether at least one group member was accepted.</summary>
    public bool Accepted => AcceptedCount > 0;

    /// <summary>Creates one immutable group submission result.</summary>
    /// <param name="status">The aggregate outcome.</param>
    /// <param name="items">The member results in submission order.</param>
    internal AiGroupCommandResult(
        AiCommandStatus status,
        IEnumerable<AiGroupCommandItemResult> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        Status = status;
        AiGroupCommandItemResult[] itemArray = items.ToArray();
        Items = Array.AsReadOnly(itemArray);
        AcceptedCount = itemArray.Count(item => item.Accepted);
    }

    /// <summary>Converts a result to the accepted count used by older call sites.</summary>
    /// <param name="result">The group result.</param>
    public static implicit operator int(AiGroupCommandResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.AcceptedCount;
    }
}
