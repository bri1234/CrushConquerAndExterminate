namespace GameAi.EconomyModel;

/// <summary>A materialized, immutable sequence of intents in execution order.</summary>
/// <remarks>The host validates the decision against its context before executing it.</remarks>
public sealed class EconomyDecision
{
    /// <summary>Gets the decision that submits no new work.</summary>
    public static EconomyDecision Wait { get; } = new([]);

    /// <summary>Gets the proposed intents in execution order.</summary>
    public IReadOnlyList<EconomyActionIntent> Actions { get; }

    /// <summary>Copies the intents and rejects missing or duplicate identities.</summary>
    public EconomyDecision(IEnumerable<EconomyActionIntent> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        var copy = actions.ToArray();
        var ids = new HashSet<Guid>();
        foreach (var intent in copy)
        {
            ValidateIntent(intent);
            if (!ids.Add(intent.Id))
            {
                throw new ArgumentException("A decision cannot repeat an intent ID.", nameof(actions));
            }
        }

        Actions = Array.AsReadOnly(copy);
    }

    /// <summary>Checks identity and basic command shape; feasibility belongs to the execution adapter.</summary>
    internal static void ValidateIntent(EconomyActionIntent intent)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(intent.Action);
        if (intent.Id == Guid.Empty || intent.GoalId == Guid.Empty || !Enum.IsDefined(intent.Action.Kind) ||
            intent.Action.Quantity <= 0 || intent.Action.ProductId < 0 || intent.Action.ProducerId < 0 ||
            intent.Action.TargetId < 0 || intent.Action.SourceId < 0)
        {
            throw new ArgumentException("An intent requires valid identities and a known action with positive quantity.", nameof(intent));
        }

        var action = intent.Action;
        bool valid = action.Kind switch
        {
            EconomyActionKind.Produce => action.ProductId > 0 && action.ProducerId > 0,
            EconomyActionKind.Upgrade => action.ProducerId > 0 && action.TargetId > 0,
            EconomyActionKind.PauseUpgrade or EconomyActionKind.ResumeUpgrade => action.TargetId > 0,
            EconomyActionKind.Deploy => action.ProductId > 0,
            EconomyActionKind.Wait => true,
            _ => false,
        };
        if (!valid || action.Kind != EconomyActionKind.Produce && action.Quantity != 1)
        {
            throw new ArgumentException("Action is missing a required identifier or has an unsupported quantity.", nameof(intent));
        }
    }
}
