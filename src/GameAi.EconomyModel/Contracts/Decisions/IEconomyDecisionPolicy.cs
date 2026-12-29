namespace GameAi.EconomyModel;

/// <summary>Chooses economic actions for one player from detached observations and current demand.</summary>
/// <remarks>
/// Create one instance per player and episode. The host validates and executes the returned intents,
/// then supplies pending work and feedback on the next decision. Implementations may be scripted,
/// rule-based or learned. This interface does not change the existing simulation policy contract.
/// </remarks>
public interface IEconomyDecisionPolicy
{
    /// <summary>Returns ordered intents; an empty decision means wait. The context may be retained.</summary>
    EconomyDecision Decide(EconomyDecisionContext context);
}
