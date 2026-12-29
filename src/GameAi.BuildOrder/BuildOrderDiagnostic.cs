namespace GameAi.BuildOrder;

/// <summary>Kind of a finding about a build order.</summary>
public enum BuildOrderDiagnosticKind
{
    /// <summary>A prerequisite of the entry is missing before it; the normalizer inserts it.</summary>
    MissingPrerequisite,

    /// <summary>The entry can never be executed in this match; the normalizer removes it.</summary>
    Unreachable,

    /// <summary>The step is already covered by an inserted prerequisite or the entry is a duplicate; the normalizer removes it.</summary>
    Redundant,

    /// <summary>The <c>Wait</c> or parameter entry has no effect; the normalizer removes it.</summary>
    Ineffective,
}

/// <summary>
/// One finding about an entry of a build order. <see cref="Index"/> is the position in the input's
/// step list, or in its sustain list when <see cref="InSustain"/> is set. <see cref="DefinitionId"/>
/// names the inserted prerequisite for <see cref="BuildOrderDiagnosticKind.MissingPrerequisite"/>,
/// otherwise the definition of the entry, and is zero for <c>Wait</c> and parameter entries.
/// </summary>
public sealed record BuildOrderDiagnostic(BuildOrderDiagnosticKind Kind, int Index, bool InSustain, int DefinitionId, string Message)
{
    /// <summary>Whether the finding makes the build order invalid; the other kinds only change its form.</summary>
    public bool IsError => Kind is BuildOrderDiagnosticKind.MissingPrerequisite or BuildOrderDiagnosticKind.Unreachable;
}
