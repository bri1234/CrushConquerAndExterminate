namespace GameAi.EconomyModel;

/// <summary>A proposed command identified across decisions independently of any eventual production order.</summary>
/// <param name="Id">Episode-local identifier; retransmission uses the same ID and payload.</param>
/// <param name="Action">Abstract command to validate and execute through the host.</param>
/// <param name="GoalId">Optional goal served by the action; infrastructure may serve several goals.</param>
public sealed record EconomyActionIntent(Guid Id, EconomyAction Action, Guid? GoalId = null);

/// <summary>Work submitted but not yet included in the observation's orders, units or buildings.</summary>
/// <param name="Intent">Submitted intent, including work whose original goal was withdrawn.</param>
/// <param name="ReservedResources">Unpaid cost reserved by the host, not already included in observed orders.</param>
/// <remarks>
/// The host removes this entry once its effect is observed or it is rejected/cancelled. A matching
/// order ID alone is insufficient: an added quantity may still be in transit to an existing queue.
/// Include all spending in the delegated budget, including pending work originating in other managers.
/// </remarks>
public sealed record EconomyPendingAction(EconomyActionIntent Intent, long ReservedResources);

/// <summary>Result of attempting an intent, independent of eventual production completion.</summary>
public enum EconomyActionStatus
{
    /// <summary>The command was accepted; its effects may not be visible yet.</summary>
    Accepted,

    /// <summary>The intent is retained for retry and remains pending.</summary>
    Deferred,

    /// <summary>The intent was dropped and its reservation released.</summary>
    Rejected,

    /// <summary>No economic command was submitted or reserved; the policy may choose again after site clearance.</summary>
    WaitingForPlacement
}

/// <summary>Latest execution result per attempted intent since the previous decision; completion comes from observations.</summary>
/// <param name="IntentId">Identifier of the attempted intent.</param>
/// <param name="Status">Acceptance, deferral or rejection.</param>
/// <param name="Reason">Explanation for diagnostics, required for deferral and rejection.</param>
/// <param name="OrderId">Optional stable model ID of the associated observed or forthcoming order.</param>
public sealed record EconomyActionFeedback(Guid IntentId, EconomyActionStatus Status, string? Reason = null, int? OrderId = null);
