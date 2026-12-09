using System.Collections.Immutable;
using HaMi.Agentic;

namespace HaMi.Knowledge.Contracts;

/// <summary>Four mutually exclusive domain outcomes for one information need.</summary>
/// <remarks>Technical failure and cancellation remain in the Foundation execution result.</remarks>
public union KnowledgeResult(InformationNeedFulfilled, InformationNeedPartiallyFulfilled,
    InformationNeedNotFulfilled, InformationNeedClarificationRequired);

/// <summary>Revision-specific source identity and descriptive metadata.</summary>
public sealed record SourceReference(string SourceId, string Revision, string Locator,
    string? Title = null, DateTimeOffset? PublishedAt = null, DateTimeOffset? ObservedAt = null);

/// <summary>The supplied, unmodified text for one source revision.</summary>
public sealed record KnowledgeSource(SourceReference Reference, string Text);

/// <summary>The immutable source view admitted by trusted composition for this executor.</summary>
/// <remarks>Data shape only, not a permission grant. Invalid inputs must fail at the execution or completion boundary.</remarks>
public sealed record KnowledgeScope(ImmutableArray<KnowledgeSource> Sources, DateTimeOffset ReferenceTime);

/// <summary>A nonempty, zero-based UTF-16 range in the exact supplied source revision.</summary>
public sealed record PassageReference(string SourceId, string Revision, int Start, int Length);

/// <summary>Distinguishes a direct source statement from a supported inference.</summary>
public enum StatementKind { Direct, Derived }

/// <summary>An assertion supported by concrete passages; structural validity is not semantic proof.</summary>
public sealed record GroundedStatement(string Text, StatementKind Kind, ImmutableArray<PassageReference> Evidence);

/// <summary>A source find with passages supporting its relevance to the need.</summary>
public sealed record SourceMatch(SourceReference Source, ImmutableArray<PassageReference> RelevanceEvidence);

/// <summary>A required part satisfied by source finds and/or grounded statements.</summary>
public sealed record FulfilledNeedPart(string Description, ImmutableArray<SourceMatch> Sources,
    ImmutableArray<GroundedStatement> Statements);

/// <summary>Distinguishes missing support, unresolved conflict, and missing current evidence.</summary>
public enum KnowledgeLimit { InsufficientEvidence, ConflictingEvidence, InsufficientCurrency }

/// <summary>A determined but unfulfilled required part, with explicit limitations and optional grounded context.</summary>
public sealed record OpenNeedPart(string Description, KnowledgeLimit Limit, string Explanation,
    ImmutableArray<GroundedStatement> Context);

// Factories validate structural admissibility relative to the supplied source view.
// They do not determine whether a claim is true or a passage semantically supports it.
/// <summary>All required parts of the determined need are fulfilled.</summary>
public sealed class InformationNeedFulfilled
{
    private InformationNeedFulfilled(ImmutableArray<FulfilledNeedPart> fulfilledParts) => FulfilledParts = fulfilledParts;
    public ImmutableArray<FulfilledNeedPart> FulfilledParts { get; }
    /// <summary>Completes with a nonempty, structurally valid fulfilled partition, or fails technically.</summary>
    public static ExecutionResult<KnowledgeResult> Complete(KnowledgeScope scope,
        ImmutableArray<FulfilledNeedPart> fulfilledParts) =>
        ResultValidation.ValidScope(scope) && ResultValidation.ValidFulfilledParts(scope, fulfilledParts)
            ? ExecutionCompleted<KnowledgeResult>.Create(new InformationNeedFulfilled(fulfilledParts))
            : new ExecutionFailed();
}

/// <summary>At least one required part is fulfilled and at least one remains open.</summary>
public sealed class InformationNeedPartiallyFulfilled
{
    private InformationNeedPartiallyFulfilled(ImmutableArray<FulfilledNeedPart> fulfilledParts,
        ImmutableArray<OpenNeedPart> openParts) { FulfilledParts = fulfilledParts; OpenParts = openParts; }
    public ImmutableArray<FulfilledNeedPart> FulfilledParts { get; }
    public ImmutableArray<OpenNeedPart> OpenParts { get; }
    /// <summary>Completes with two nonempty, structurally valid and nonoverlapping partitions.</summary>
    public static ExecutionResult<KnowledgeResult> Complete(KnowledgeScope scope,
        ImmutableArray<FulfilledNeedPart> fulfilledParts, ImmutableArray<OpenNeedPart> openParts) =>
        ResultValidation.ValidScope(scope) && ResultValidation.ValidFulfilledParts(scope, fulfilledParts) &&
        ResultValidation.ValidOpenParts(scope, openParts) &&
        ResultValidation.UniqueDescriptions(fulfilledParts.Select(p => p.Description).Concat(openParts.Select(p => p.Description)))
            ? ExecutionCompleted<KnowledgeResult>.Create(new InformationNeedPartiallyFulfilled(fulfilledParts, openParts))
            : new ExecutionFailed();
}

/// <summary>No required part of the determined need is fulfilled.</summary>
public sealed class InformationNeedNotFulfilled
{
    private InformationNeedNotFulfilled(ImmutableArray<OpenNeedPart> openParts) => OpenParts = openParts;
    public ImmutableArray<OpenNeedPart> OpenParts { get; }
    /// <summary>Completes with a nonempty, structurally valid open partition, even for an empty source view.</summary>
    public static ExecutionResult<KnowledgeResult> Complete(KnowledgeScope scope,
        ImmutableArray<OpenNeedPart> openParts) =>
        ResultValidation.ValidScope(scope) && ResultValidation.ValidOpenParts(scope, openParts)
            ? ExecutionCompleted<KnowledgeResult>.Create(new InformationNeedNotFulfilled(openParts))
            : new ExecutionFailed();
}

/// <summary>The need cannot yet be determined because essential ambiguity remains.</summary>
public sealed class InformationNeedClarificationRequired
{
    private InformationNeedClarificationRequired(string question, ImmutableArray<GroundedStatement> context)
    { Question = question; Context = context; }
    public string Question { get; }
    public ImmutableArray<GroundedStatement> Context { get; }
    /// <summary>Completes with a nonblank clarification question and structurally valid grounded context.</summary>
    public static ExecutionResult<KnowledgeResult> Complete(KnowledgeScope scope, string question,
        ImmutableArray<GroundedStatement> context) =>
        ResultValidation.ValidScope(scope) && !string.IsNullOrWhiteSpace(question) &&
        ResultValidation.ValidStatements(scope, context)
            ? ExecutionCompleted<KnowledgeResult>.Create(new InformationNeedClarificationRequired(question, context))
            : new ExecutionFailed();
}

/// <summary>Shared structural predicates for the four terminal case factories.</summary>
/// <remarks>Scope and child values are treated as untrusted data shapes until checked. No source is opened or changed here.</remarks>
internal static class ResultValidation
{
    internal static bool ValidScope(KnowledgeScope? scope)
    {
        if (scope is null || scope.Sources.IsDefault) return false;

        var identities = new HashSet<(string SourceId, string Revision)>();
        foreach (var source in scope.Sources)
        {
            if (source is null || source.Text is null || !ValidReference(source.Reference) ||
                !identities.Add((source.Reference.SourceId, source.Reference.Revision)))
                return false;
        }
        return true;
    }

    private static bool ValidReference(SourceReference? reference) => reference is not null &&
        !string.IsNullOrWhiteSpace(reference.SourceId) && !string.IsNullOrWhiteSpace(reference.Revision) &&
        !string.IsNullOrWhiteSpace(reference.Locator);

    // Called only after the scope is validated. Subtraction avoids overflowing Start + Length.
    private static bool ValidPassage(KnowledgeScope scope, PassageReference? passage) =>
        passage is not null && passage.Start >= 0 && passage.Length > 0 &&
        scope.Sources.Any(source => source.Reference.SourceId == passage.SourceId &&
            source.Reference.Revision == passage.Revision && passage.Start <= source.Text.Length &&
            passage.Length <= source.Text.Length - passage.Start);

    private static bool ValidEvidence(KnowledgeScope scope, ImmutableArray<PassageReference> evidence) =>
        !evidence.IsDefaultOrEmpty && evidence.All(passage => ValidPassage(scope, passage));

    internal static bool ValidStatements(KnowledgeScope scope, ImmutableArray<GroundedStatement> statements) =>
        !statements.IsDefault && statements.All(statement => statement is not null &&
            !string.IsNullOrWhiteSpace(statement.Text) && Enum.IsDefined(statement.Kind) &&
            ValidEvidence(scope, statement.Evidence));

    private static bool ValidMatches(KnowledgeScope scope, ImmutableArray<SourceMatch> matches) =>
        !matches.IsDefault && matches.All(match => match is not null && ValidReference(match.Source) &&
            scope.Sources.Any(source => source.Reference == match.Source) &&
            ValidEvidence(scope, match.RelevanceEvidence) &&
            match.RelevanceEvidence.All(passage => passage.SourceId == match.Source.SourceId &&
                passage.Revision == match.Source.Revision));

    // Ordinal equality detects repeated descriptions; it does not claim semantic equivalence detection.
    internal static bool UniqueDescriptions(IEnumerable<string> descriptions)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return descriptions.All(seen.Add);
    }

    internal static bool ValidFulfilledParts(KnowledgeScope scope, ImmutableArray<FulfilledNeedPart> parts) =>
        !parts.IsDefaultOrEmpty && parts.All(part => part is not null &&
            !string.IsNullOrWhiteSpace(part.Description) && ValidMatches(scope, part.Sources) &&
            ValidStatements(scope, part.Statements) && (!part.Sources.IsEmpty || !part.Statements.IsEmpty)) &&
        UniqueDescriptions(parts.Select(part => part.Description));

    internal static bool ValidOpenParts(KnowledgeScope scope, ImmutableArray<OpenNeedPart> parts) =>
        !parts.IsDefaultOrEmpty && parts.All(part => part is not null &&
            !string.IsNullOrWhiteSpace(part.Description) && Enum.IsDefined(part.Limit) &&
            !string.IsNullOrWhiteSpace(part.Explanation) && ValidStatements(scope, part.Context)) &&
        UniqueDescriptions(parts.Select(part => part.Description));
}
