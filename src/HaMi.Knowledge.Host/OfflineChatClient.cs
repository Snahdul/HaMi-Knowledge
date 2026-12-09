using Microsoft.Extensions.AI;

// External scripted responses are a test fixture, never a semantic oracle or real provider.
internal sealed record ScriptedResponse(bool Structured, string Response, string? ExpectedUser, string? ExpectedInstructions);

internal sealed class OfflineChatClient(IEnumerable<ScriptedResponse> responses) : IChatClient
{
    private readonly Queue<ScriptedResponse> pending = new(responses);
    internal int Calls { get; private set; }
    internal bool HasPendingResponses => pending.Count != 0;
    internal bool UnexpectedRequest { get; private set; }

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        var user = messages.LastOrDefault(m => m.Role == ChatRole.User)?.Text;
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<ChatResponse>(cancellationToken);
        if (options?.Tools?.Count > 0 || !pending.TryDequeue(out var next) ||
            next.Structured != (options?.ResponseFormat is ChatResponseFormatJson { Schema: not null }) ||
            next.ExpectedUser is not null && next.ExpectedUser != user ||
            next.ExpectedInstructions is not null && !(options?.Instructions?.Contains(next.ExpectedInstructions, StringComparison.Ordinal) ?? false))
        {
            UnexpectedRequest = true;
            return Task.FromException<ChatResponse>(new InvalidOperationException("Unexpected offline fixture request."));
        }
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, next.Response))
            { FinishReason = ChatFinishReason.Stop });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
        ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        UnexpectedRequest = true;
        throw new NotSupportedException("The offline fixture does not support streaming.");
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    public void Dispose() { }
}
