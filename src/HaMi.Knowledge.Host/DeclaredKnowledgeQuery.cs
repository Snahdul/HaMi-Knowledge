using HaMi.Agentic;

/// <summary>Binds an explicitly declared knowledge operation to its request and composed capability.</summary>
/// <remarks>The text is an argument to the selected operation, not a general intent to infer.
/// This adapter neither grants permission nor resolves the information need.</remarks>
internal sealed class DeclaredKnowledgeQuery(string? input, OfferedCapability? selected)
    : IIntentRecognition, ICapabilityMatcher
{
    private const string GoalPrefix = "Bearbeite die ausdrücklich gewählte Wissensabfrage anhand des autorisierten Bestands: ";
    private readonly string? declaredInput = input?.Trim();

    public Task<IntentRecognitionResult> RecognizeAsync(ValidatedInput input,
        CancellationToken cancellationToken = default)
    {
        IntentRecognitionResult result = cancellationToken.IsCancellationRequested
            ? new IntentRecognitionCancelled()
            : input is not null && !string.IsNullOrWhiteSpace(declaredInput) &&
                string.Equals(input.Text, declaredInput, StringComparison.Ordinal)
                ? IntentRecognized.Create(input, GoalPrefix + declaredInput)
                : new IntentRecognitionFailed();
        return Task.FromResult(result);
    }

    public Task<CapabilityMatchResult> MatchAsync(string goal, IReadOnlyList<OfferedCapability> capabilities,
        CancellationToken cancellationToken = default)
    {
        CapabilityMatchResult result = Match(goal, capabilities, cancellationToken);
        return Task.FromResult(result);
    }

    private CapabilityMatchResult Match(string goal, IReadOnlyList<OfferedCapability> capabilities,
        CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return new CapabilityMatchCancelled();
        if (string.IsNullOrWhiteSpace(declaredInput) ||
            !string.Equals(goal, GoalPrefix + declaredInput, StringComparison.Ordinal) ||
            capabilities is null)
            return new CapabilityMatchFailed();
        if (selected is null)
            return new CapabilitiesMatched([]);
        if (selected.Id != "knowledge" || selected.ExecutionPolicy != ExecutionPolicy.ModelEnabled ||
            string.IsNullOrWhiteSpace(selected.Description))
            return new CapabilityMatchFailed();

        // A matching identifier alone cannot substitute another offered instance.
        var found = false;
        foreach (var capability in capabilities)
        {
            if (token.IsCancellationRequested)
                return new CapabilityMatchCancelled();
            if (capability is null)
                return new CapabilityMatchFailed();
            if (!string.Equals(capability.Id, selected.Id, StringComparison.Ordinal))
                continue;
            if (found || !ReferenceEquals(capability, selected))
                return new CapabilityMatchFailed();
            found = true;
        }

        return token.IsCancellationRequested
            ? new CapabilityMatchCancelled()
            : new CapabilitiesMatched(found ? [selected.Id] : []);
    }
}
