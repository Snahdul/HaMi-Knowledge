using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using HaMi.Agentic;
using HaMi.Agentic.Maf;
using HaMi.Knowledge.Contracts;
using Microsoft.Extensions.AI;

namespace HaMi.Knowledge;

/// <summary>Trusted composition of one native Knowledge execution for one host request.</summary>
/// <remarks>Construct a fresh instance per request. The source callback is not called until the
/// native executor verifies its grant. Only its validated, actually projected snapshot may
/// support the final result. This factory grants no authority of its own.</remarks>
public static class KnowledgeExecution
{
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Creates a native, tool-free executor with an immutable admitted revision list and one model request.</summary>
    public static IAgentExecution<KnowledgeResult> CreateWithContext(
        ImmutableArray<SourceReference> authorizedSources, DateTimeOffset referenceTime, IChatClient client,
        Func<ImmutableArray<SourceReference>, IntentRecognized, CancellationToken, Task<ContextProvisionResult>> provide)
    {
        // This closure belongs only to the executor composed for this host request,
        // never to the type, provider singleton, or another request. On projection
        // consume the snapshot; after failure/cancellation the host discards the executor.
        PassageProtocol? projected = null;
        int started = 0;
        // The Foundation supplies the authorized context before the guarded native request,
        // but does not expose per-context ChatOptions. Bind only the response schema
        // here; the Foundation retains authorization, message validation and budgets.
        var requestClient = new AssessmentClient(client, () => Volatile.Read(ref projected));
        return MafAgentExecution<KnowledgeResult>.CreateWithContext(
            new OfferedCapability("knowledge", "Find sources and answer questions within an authorized knowledge scope.", ExecutionPolicy.ModelEnabled),
            requestClient, message =>
            {
                var projection = Interlocked.Exchange(ref projected, null);
                // The native projection boundary uses an invalid default union
                // as its technical failure sentinel, never as a domain outcome.
                if (projection is null) return default;
                return PassageAssessment.Project(message.Text, projection).Value is
                    ExecutionCompleted<KnowledgeResult> completed ? completed.Output : default;
            },
            authorizedSources, async (allowed, intent, token) =>
            {
                if (token.IsCancellationRequested) return new ContextProvisionCancelled();
                // An executor is request-owned. Reject accidental reuse rather than
                // letting another authorized run overwrite this projection slot.
                if (Interlocked.Exchange(ref started, 1) != 0) return new ContextProvisionFailed();
                if (!ValidReferences(allowed)) return new ContextProvisionFailed();

                KnowledgeScope snapshot;
                if (allowed.IsEmpty)
                    snapshot = new([], referenceTime);
                else
                {
                    var provision = await provide(allowed, intent, token);
                    if (token.IsCancellationRequested) return new ContextProvisionCancelled();
                    switch (provision)
                    {
                        case ContextProvisionCancelled: return new ContextProvisionCancelled();
                        case ContextProvisionFailed: return new ContextProvisionFailed();
                        case ContextProvided supplied:
                            var parsed = JsonSerializer.Deserialize<KnowledgeScope>(supplied.Text, StrictJson);
                            if (parsed is null || !ValidSnapshot(parsed, allowed, referenceTime))
                                return new ContextProvisionFailed();
                            snapshot = parsed;
                            break;
                        case null: return new ContextProvisionFailed();
                    }
                }

                var projection = new PassageProtocol(snapshot);
                if (token.IsCancellationRequested) return new ContextProvisionCancelled();
                Interlocked.Exchange(ref projected, projection);
                return ContextProvided.Create(projection.Context);
            });
    }

    private static bool ValidReferences(ImmutableArray<SourceReference> allowed) =>
        !allowed.IsDefault && allowed.All(r => r is not null &&
            !string.IsNullOrWhiteSpace(r.SourceId) && !string.IsNullOrWhiteSpace(r.Revision) &&
            !string.IsNullOrWhiteSpace(r.Locator)) &&
        allowed.Select(r => (r.SourceId, r.Revision)).Distinct().Count() == allowed.Length;

    private static bool ValidSnapshot(KnowledgeScope scope, ImmutableArray<SourceReference> allowed, DateTimeOffset referenceTime) =>
        scope.ReferenceTime == referenceTime && !scope.Sources.IsDefault && scope.Sources.Length <= 3 &&
        scope.Sources.All(s => s is not null && s.Reference is not null && s.Text is not null &&
            allowed.Contains(s.Reference)) &&
        scope.Sources.Select(s => (s.Reference.SourceId, s.Reference.Revision)).Distinct().Count() == scope.Sources.Length;

    // Non-owning, one-request schema adapter. The caller owns the admitted client.
    // It may be shared with recognition/routing or other independently composed executors.
    private sealed class AssessmentClient(IChatClient inner, Func<PassageProtocol?> current) : IChatClient
    {
        private int requested;

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled<ChatResponse>(cancellationToken);

            var projection = current();
            var input = messages.ToArray();
            if (projection is null || Interlocked.Exchange(ref requested, 1) != 0 ||
                input.Length != 2 || input[0].Role != ChatRole.User || input[1].Role != ChatRole.User ||
                input[1].Text != projection.Context)
                return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, ""))
                    { FinishReason = ChatFinishReason.Length });

            var configured = options?.Clone() ?? new ChatOptions();
            configured.ResponseFormat = ChatResponseFormat.ForJsonSchema(projection.Schema, "knowledge_assessment");
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled<ChatResponse>(cancellationToken);
            return inner.GetResponseAsync(input, configured, cancellationToken);
        }

        // The native context executor already excludes streaming. Do not expose
        // an alternate path to the admitted client if this adapter is misused.
        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            if (!cancellationToken.IsCancellationRequested)
                yield return new ChatResponseUpdate { FinishReason = ChatFinishReason.Length };
        }

        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

        public void Dispose() { }
    }
}
