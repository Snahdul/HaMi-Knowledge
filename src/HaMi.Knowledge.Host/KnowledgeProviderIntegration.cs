using Microsoft.Extensions.AI;
using OpenAI.Responses;
using System.Text.Json;
using System.Text.Json.Nodes;

// The pinned Responses SDK marks these native types experimental. Keep the
// exception local to this integration boundary and reverify on SDK upgrades.
#pragma warning disable OPENAI001

/// <summary>Explicit provider adaptation at the trusted Knowledge host boundary.</summary>
public static class KnowledgeProviderIntegration
{
    /// <summary>Adapts a caller-selected native OpenAI Responses chat client.</summary>
    /// <remarks>The caller owns the client, model selection, credentials and transport policy.
    /// This adapter does not create clients, retry, select providers, or authorize effects.
    /// Only the named Knowledge assessment schema requires the provider envelope;
    /// other schemas retain their native MEAI representation.</remarks>
    public static IChatClient AdaptOpenAI(IChatClient nativeClient)
    {
        ArgumentNullException.ThrowIfNull(nativeClient);
        return new ResponsesClient(nativeClient);
    }

    private sealed class ResponsesClient(IChatClient inner) : IChatClient
    {
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // The admitted single-request pipeline does not expose tools or streaming.
            if (options?.Tools?.Count > 0)
                return Rejected();

            var format = options?.ResponseFormat as ChatResponseFormatJson;
            var assessment = format?.SchemaName == "knowledge_assessment";
            var configured = options?.Clone() ?? new ChatOptions();
            if (assessment)
            {
                if (format?.Schema is not { } schema)
                    return Rejected();

                // The native MEAI schema transformation loses required wire constraints.
                // Use the SDK's strict schema option for this disjoint, named protocol.
                var envelope = Envelope(schema);
                configured.ResponseFormat = null;
                configured.RawRepresentationFactory = _ => new CreateResponseOptions
                {
                    StoredOutputEnabled = false,
                    TextOptions = new()
                    {
                        TextFormat = ResponseTextFormat.CreateJsonSchemaFormat(
                            "knowledge_assessment", BinaryData.FromString(envelope.GetRawText()), null, true)
                    }
                };
            }
            else
            {
                // Preserve the native schema and MEAI options for recognition/routing.
                configured.RawRepresentationFactory = _ => new CreateResponseOptions
                {
                    StoredOutputEnabled = false
                };
            }

            // Native SDK errors propagate to the technical execution boundary.
            // Cancellation is never replaced with an empty assessment.
            var response = await inner.GetResponseAsync(messages, configured, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryGetCompletedText(response, out var text))
                return Rejected();

            if (!assessment)
                return response;

            // Strip only the provider envelope. The Knowledge module alone parses
            // and evaluates the enclosed assessment and its authorized evidence.
            try
            {
                using var document = JsonDocument.Parse(text);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 1 ||
                    !root.TryGetProperty("AssessmentResult", out var value) || value.ValueKind != JsonValueKind.Object)
                    return Rejected();

                cancellationToken.ThrowIfCancellationRequested();
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, value.GetRawText()))
                {
                    FinishReason = response.FinishReason,
                    Usage = response.Usage
                };
            }
            catch (JsonException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Rejected();
            }
        }

        // MEAI 11.1.0 derives Stop for completed Responses. Require that native
        // result, not a local inference from absent or contradictory metadata.
        private static bool TryGetCompletedText(ChatResponse response, out string text)
        {
            text = "";
            if (response.FinishReason != ChatFinishReason.Stop ||
                response.RawRepresentation is not ResponseResult native ||
                native.Status != ResponseStatus.Completed || native.Error is not null ||
                native.IncompleteStatusDetails is not null)
                return false;

            var assistant = native.OutputItems.OfType<MessageResponseItem>().ToArray();
            if (native.OutputItems.Any(item => item is not (MessageResponseItem or ReasoningResponseItem)) ||
                native.OutputItems.OfType<ReasoningResponseItem>().Any(item =>
                    item.Status is { } status && status != ReasoningStatus.Completed) ||
                assistant.Length != 1 || assistant[0].Role != MessageRole.Assistant ||
                assistant[0].Status != MessageStatus.Completed || assistant[0].Content.Count != 1 ||
                assistant[0].Content[0].Kind != ResponseContentPartKind.OutputText ||
                string.IsNullOrWhiteSpace(assistant[0].Content[0].Text) ||
                response.Messages.Count != 1 || response.Messages[0].Role != ChatRole.Assistant ||
                response.Messages.SelectMany(message => message.Contents).Any(content => content is FunctionCallContent) ||
                !string.Equals(response.Text, assistant[0].Content[0].Text, StringComparison.Ordinal))
                return false;

            text = assistant[0].Content[0].Text!;
            return true;
        }

        // No regular finish reason or content is asserted for an unverified result.
        private static ChatResponse Rejected() => new(new ChatMessage(ChatRole.Assistant, ""));

        // These schema transformations preserve the frozen disjoint assessment
        // alternatives and their bounds; the only additional field is the envelope.
        private static JsonElement Envelope(JsonElement schema)
        {
            static JsonNode Adapt(JsonNode node)
            {
                if (node is JsonArray array)
                    return new JsonArray(array.Select(value => value is null ? null : Adapt(value)).ToArray());
                if (node is not JsonObject source)
                    return node.DeepClone();

                var adapted = new JsonObject();
                foreach (var (key, value) in source)
                {
                    if (key == "oneOf")
                        adapted["anyOf"] = Adapt(value!);
                    else if (key == "const")
                        adapted["enum"] = new JsonArray(value!.DeepClone());
                    else if (key == "minLength" && value!.GetValue<int>() == 1)
                        adapted["pattern"] = @"[\s\S]+";
                    else
                        adapted[key] = value is null ? null : Adapt(value);
                }
                return adapted;
            }

            return JsonSerializer.SerializeToElement(new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["AssessmentResult"] = Adapt(JsonNode.Parse(schema.GetRawText())!) },
                ["required"] = new JsonArray(JsonValue.Create("AssessmentResult")),
                ["additionalProperties"] = false
            });
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Knowledge provider integration does not support streaming.");

        // Do not expose a bypass to the caller-owned transport or dispose it.
        public object? GetService(Type serviceType, object? serviceKey = null) =>
            serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

        public void Dispose() { }
    }
}

#pragma warning restore OPENAI001
