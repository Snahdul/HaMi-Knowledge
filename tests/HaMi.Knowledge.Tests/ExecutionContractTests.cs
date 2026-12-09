using HaMi.Agentic;
using HaMi.Knowledge.Contracts;
using Microsoft.Extensions.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Knowledge.Tests;

[TestClass]
public sealed class ExecutionContractTests
{
    private static readonly KnowledgeScope EmptyScope = new([], new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero));
    private const string Question = "Welche Farbe hat die Schaltzentrale Epsilon?";

    [TestMethod, Description("AT06: empty admitted corpus produces a valid open need without unnecessary model calls.")]
    public async Task EmptyScopeCompletesAsNotFulfilled()
    {
        using var client = new ForbiddenClient();
        var executor = new KnowledgeExecution(EmptyScope, client);
        var result = await executor.ExecuteAsync(await Grant(executor));
        Assert.IsTrue(result.Value is ExecutionCompleted<KnowledgeResult> { Output.Value: InformationNeedNotFulfilled });
        Assert.AreEqual(0, client.Calls);
        var output = (InformationNeedNotFulfilled)((ExecutionCompleted<KnowledgeResult>)result.Value!).Output.Value!;
        Assert.IsTrue(output.OpenParts.Length > 0);
        Assert.IsTrue(output.OpenParts.All(x => x.Limit == KnowledgeLimit.InsufficientEvidence && x.Context.IsEmpty));
    }

    [TestMethod, Description("PRE03: a grant for another instance cannot authorize this executor.")]
    public async Task ForeignGrantFailsBeforeProviderCall()
    {
        using var client = new ForbiddenClient();
        var executor = new KnowledgeExecution(EmptyScope, client);
        var other = new KnowledgeExecution(EmptyScope, client);
        Assert.IsTrue(await executor.ExecuteAsync(await Grant(other)) is ExecutionFailed);
        Assert.IsTrue(await executor.ExecuteAsync(null!) is ExecutionFailed);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod, Description("Cancellation before execution remains technical cancellation, not domain nonfulfillment.")]
    public async Task PreCancellationIsPreserved()
    {
        using var client = new ForbiddenClient();
        var executor = new KnowledgeExecution(EmptyScope, client);
        var grant = await Grant(executor);
        Assert.IsTrue(await executor.ExecuteAsync(grant, new CancellationToken(true)) is ExecutionCancelled);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod, Description("PRE02: invalid admitted source data fails technically before provider use.")]
    public async Task InvalidScopeIsNotDomainNonfulfillment()
    {
        using var client = new ForbiddenClient();
        var executor = new KnowledgeExecution(EmptyScope with { Sources = default }, client);
        Assert.IsTrue(await executor.ExecuteAsync(await Grant(executor)) is ExecutionFailed);
        Assert.AreEqual(0, client.Calls);
    }

    [TestMethod, Description("PRE03: native Foundation authorization prevents Knowledge execution when denied.")]
    public async Task DeniedProcessingDoesNotUseKnowledgeProvider()
    {
        using var client = new ForbiddenClient();
        var executor = new KnowledgeExecution(EmptyScope, client);
        var processing = new AgentProcessing<KnowledgeResult>(new Recognizer(), new AgentRouting(new Matcher()), [executor], (_, _) => false, []);
        Assert.IsTrue(await processing.ProcessAsync(Question) is ExecutionDenied);
        Assert.AreEqual(0, client.Calls);
    }

    private static async Task<ExecutionGranted<KnowledgeResult>> Grant(IAgentExecution<KnowledgeResult> executor)
    {
        var input = ValidatedInput.Create(new InputReceived(Question)).Value as ValidatedInput ?? throw new AssertFailedException("Invalid input fixture");
        var intent = IntentRecognized.Create(input, Question).Value as IntentRecognized ?? throw new AssertFailedException("Invalid intent fixture");
        var route = (await new AgentRouting(new Matcher()).RouteAsync(intent, [executor.Capability], [])).Value as RouteSelected ?? throw new AssertFailedException("Route fixture failed");
        return ExecutionGranted<KnowledgeResult>.Authorize(route, executor, (r, e) => ReferenceEquals(r, route) && ReferenceEquals(e, executor)).Value as ExecutionGranted<KnowledgeResult>
            ?? throw new AssertFailedException("Grant fixture failed");
    }

    private sealed class Matcher : ICapabilityMatcher
    {
        public Task<CapabilityMatchResult> MatchAsync(string goal, IReadOnlyList<OfferedCapability> capabilities, CancellationToken cancellationToken = default) =>
            Task.FromResult<CapabilityMatchResult>(new CapabilitiesMatched([capabilities.Single().Id]));
    }
    private sealed class Recognizer : IIntentRecognition
    {
        public Task<IntentRecognitionResult> RecognizeAsync(ValidatedInput input, CancellationToken cancellationToken = default) => Task.FromResult(IntentRecognized.Create(input, input.Text));
    }
    private sealed class ForbiddenClient : IChatClient
    {
        public int Calls { get; private set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        { Calls++; return Task.FromException<ChatResponse>(new InvalidOperationException("Unexpected provider call in this deterministic test")); }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        { Calls++; throw new InvalidOperationException("Unexpected streaming call in this deterministic test"); }
        public object? GetService(Type serviceType, object? serviceKey = null) => serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
        public void Dispose() { }
    }
}
