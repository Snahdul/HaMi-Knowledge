using HaMi.Agentic;
using HaMi.Knowledge.Contracts;
using Microsoft.Extensions.AI;

namespace HaMi.Knowledge;

/// <summary>Executes Knowledge within the source view supplied by trusted composition.</summary>
/// <remarks>Only the deterministic execution boundary and empty-scope path are implemented.
/// Retrieval and model processing of nonempty source views are not available in this slice.</remarks>
public sealed class KnowledgeExecution : IAgentExecution<KnowledgeResult>
{
    private readonly KnowledgeScope scope;
    private readonly IChatClient client;

    /// <summary>Receives the trusted source view and the host-selected client through native DI.</summary>
    public KnowledgeExecution(KnowledgeScope scope, IChatClient client)
    {
        this.scope = scope;
        this.client = client;
    }

    /// <inheritdoc/>
    public OfferedCapability Capability { get; } = new("knowledge", "Find sources and answer questions within an authorized knowledge scope.", ExecutionPolicy.ModelEnabled);

    /// <inheritdoc/>
    public Task<ExecutionResult<KnowledgeResult>> ExecuteAsync(ExecutionGranted<KnowledgeResult> authorization,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult<ExecutionResult<KnowledgeResult>>(new ExecutionCancelled());

        // Only a grant for this exact executor and capability admits execution.
        if (authorization is null || !ReferenceEquals(authorization.Executor, this) ||
            !ReferenceEquals(authorization.Route.Capability, Capability) ||
            authorization.Route.Intent.Input is not { } input || string.IsNullOrWhiteSpace(input.Text) ||
            string.IsNullOrWhiteSpace(authorization.Route.Intent.Goal) || client is null || scope is null ||
            scope.Sources.IsDefault)
            return Task.FromResult<ExecutionResult<KnowledgeResult>>(new ExecutionFailed());

        // A nonempty scope requires the later retrieval/semantic processing slice. Do not
        // pretend that its unimplemented processing establishes a lack of relevant evidence.
        if (!scope.Sources.IsEmpty)
            return Task.FromResult<ExecutionResult<KnowledgeResult>>(new ExecutionFailed());

        // For the determined need and an empty admitted view, there is no evidence to fulfill
        // any part. Preserve the original input as a whole; do not invent subparts or claims.
        var open = new OpenNeedPart(input.Text, KnowledgeLimit.InsufficientEvidence,
            "No sources are present in the authorized knowledge scope.", []);
        var result = InformationNeedNotFulfilled.Complete(scope, [open]);
        return Task.FromResult<ExecutionResult<KnowledgeResult>>(cancellationToken.IsCancellationRequested
            ? new ExecutionCancelled() : result);
    }
}
