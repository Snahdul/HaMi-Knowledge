using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using HaMi.Agentic;
using HaMi.Knowledge.Contracts;

namespace HaMi.Knowledge;

/// <summary>A locally assessed essential part. Global fulfillment is not model-authored.</summary>
internal union PartAssessment(FulfilledNeedPart, OpenNeedPart);

/// <summary>Strict model-output parsing, authorized reference binding and deterministic aggregation.</summary>
/// <remarks>Invalid structure or references fail technically. A structurally valid assessment
/// is not proof of semantic correctness. Domain factories remain the completion authority.</remarks>
internal static class PassageAssessment
{
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed record ModelMatch(string PassageId);
    private sealed record ModelStatement(string Text, int Kind, ImmutableArray<string> Evidence);

    internal static ExecutionResult<KnowledgeResult> Project(string raw, PassageProtocol binding)
    {
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Need", out var need) ||
                need.ValueKind != JsonValueKind.String)
                return new ExecutionFailed();

            switch (need.GetString())
            {
                case "ClarificationRequired" when Exact(root, "Need", "Question", "Context"):
                    var question = root.GetProperty("Question");
                    if (question.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(question.GetString()) ||
                        !TryStatements(root.GetProperty("Context"), binding, out var context))
                        return new ExecutionFailed();

                    return InformationNeedClarificationRequired.Complete(binding.Scope, question.GetString()!, context);

                case "Determined" when Exact(root, "Need", "Parts"):
                    var array = root.GetProperty("Parts");
                    if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() == 0)
                        return new ExecutionFailed();

                    var descriptions = new HashSet<string>(StringComparer.Ordinal);
                    var parts = ImmutableArray.CreateBuilder<PartAssessment>();
                    foreach (var part in array.EnumerateArray())
                    {
                        if (part.ValueKind != JsonValueKind.Object ||
                            !part.TryGetProperty("Description", out var description) ||
                            description.ValueKind != JsonValueKind.String ||
                            string.IsNullOrWhiteSpace(description.GetString()) ||
                            !descriptions.Add(description.GetString()!) ||
                            !TryPart(part, description.GetString()!, binding, out var assessment))
                            return new ExecutionFailed();

                        parts.Add(assessment);
                    }

                    return Aggregate(binding.Scope, parts.ToImmutable());

                default:
                    return new ExecutionFailed();
            }
        }
        catch (JsonException)
        {
            // The serializer's malformed-data exception is confined to the parsing boundary.
            return new ExecutionFailed();
        }
    }

    private static bool Exact(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) return false;
        var fields = element.EnumerateObject().Select(property => property.Name).ToArray();
        return fields.Length == names.Length && fields.ToHashSet(StringComparer.Ordinal).SetEquals(names);
    }

    private static bool TryPart(JsonElement part, string description, PassageProtocol binding, out PartAssessment result)
    {
        result = default;
        if (!part.TryGetProperty("Assessment", out var tag) || tag.ValueKind != JsonValueKind.String)
            return false;

        switch (tag.GetString())
        {
            case "Fulfilled" when Exact(part, "Assessment", "Description", "Sources", "Statements"):
                if (!TryMatches(part.GetProperty("Sources"), binding, out var matches) ||
                    !TryStatements(part.GetProperty("Statements"), binding, out var statements) ||
                    matches.IsEmpty && statements.IsEmpty)
                    return false;

                result = new FulfilledNeedPart(description, matches, statements);
                return true;

            case "Open" when Exact(part, "Assessment", "Description", "Limit", "Explanation", "Context"):
                var limit = part.GetProperty("Limit");
                var explanation = part.GetProperty("Explanation");
                if (limit.ValueKind != JsonValueKind.Number || !limit.TryGetInt32(out var number) ||
                    !Enum.IsDefined((KnowledgeLimit)number) ||
                    explanation.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(explanation.GetString()) ||
                    !TryStatements(part.GetProperty("Context"), binding, out var context))
                    return false;

                result = new OpenNeedPart(description, (KnowledgeLimit)number, explanation.GetString()!, context);
                return true;

            default:
                return false;
        }
    }

    private static PassageReference Whole(KnowledgeSource source) =>
        new(source.Reference.SourceId, source.Reference.Revision, 0, source.Text.Length);

    private static bool TryMatches(JsonElement element, PassageProtocol binding, out ImmutableArray<SourceMatch> result)
    {
        result = [];
        if (element.ValueKind != JsonValueKind.Array) return false;
        var matches = element.Deserialize<ImmutableArray<ModelMatch>>(StrictJson);
        if (matches.IsDefault) return false;

        var values = ImmutableArray.CreateBuilder<SourceMatch>();
        foreach (var match in matches)
        {
            if (match is null || !binding.TryResolve(match.PassageId, out var index)) return false;
            var source = binding.SourceAt(index);
            values.Add(new(source.Reference, [Whole(source)]));
        }

        result = values.ToImmutable();
        return true;
    }

    private static bool TryStatements(JsonElement element, PassageProtocol binding, out ImmutableArray<GroundedStatement> result)
    {
        result = [];
        if (element.ValueKind != JsonValueKind.Array) return false;
        var statements = element.Deserialize<ImmutableArray<ModelStatement>>(StrictJson);
        if (statements.IsDefault) return false;

        var values = ImmutableArray.CreateBuilder<GroundedStatement>();
        foreach (var statement in statements)
        {
            if (statement is null || string.IsNullOrWhiteSpace(statement.Text) ||
                !Enum.IsDefined((StatementKind)statement.Kind) || statement.Evidence.IsDefaultOrEmpty)
                return false;

            var evidence = ImmutableArray.CreateBuilder<PassageReference>();
            foreach (var id in statement.Evidence)
            {
                if (!binding.TryResolve(id, out var index)) return false;
                evidence.Add(Whole(binding.SourceAt(index)));
            }

            values.Add(new(statement.Text, (StatementKind)statement.Kind, evidence.ToImmutable()));
        }

        result = values.ToImmutable();
        return true;
    }

    // Pure, stable partitioning: no model decision, no I/O, no repair.
    private static ExecutionResult<KnowledgeResult> Aggregate(KnowledgeScope scope, ImmutableArray<PartAssessment> parts)
    {
        var fulfilled = ImmutableArray.CreateBuilder<FulfilledNeedPart>();
        var opened = ImmutableArray.CreateBuilder<OpenNeedPart>();
        foreach (var part in parts)
        {
            switch (part.Value)
            {
                case FulfilledNeedPart value:
                    fulfilled.Add(value);
                    break;
                case OpenNeedPart value:
                    opened.Add(value);
                    break;
                case null:
                    return new ExecutionFailed();
            }
        }

        var fulfilledParts = fulfilled.ToImmutable();
        var openParts = opened.ToImmutable();
        return fulfilledParts.IsEmpty
            ? InformationNeedNotFulfilled.Complete(scope, openParts)
            : openParts.IsEmpty
                ? InformationNeedFulfilled.Complete(scope, fulfilledParts)
                : InformationNeedPartiallyFulfilled.Complete(scope, fulfilledParts, openParts);
    }
}
