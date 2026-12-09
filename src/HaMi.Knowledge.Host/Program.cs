using HaMi.Knowledge.Contracts;
using HaMi.Agentic;
using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Text.Json;

try
{
    // Host configuration is trusted application configuration, never the user's intent.
    var builder = Host.CreateApplicationBuilder(args);
    var configuration = builder.Configuration;
    var directory = configuration["DefinitionsDirectory"];
    if (string.IsNullOrWhiteSpace(directory))
    {
        Console.Error.WriteLine("Configure DefinitionsDirectory (an existing directory, possibly empty).");
        return 2;
    }

    // Explicit offline fixture. Replace this binding with the application's authorized
    // IChatClient for real operation; no default provider or credentials.
    if (configuration["OfflineResponses"] is { } responsesFile)
    {
        var responses = JsonSerializer.Deserialize<ScriptedResponse[]>(await File.ReadAllTextAsync(responsesFile));
        if (responses is null || responses.Any(r => r is null || r.Response is null))
        {
            Console.Error.WriteLine("Invalid offline response script.");
            return 2;
        }
        builder.Services.AddSingleton<IChatClient>(_ => new OfflineChatClient(responses));
    }
    // M1 admits the explicit, already authorized text snapshot through trusted host configuration.
    // No automatic ingestion, remote access or source selection from the user input.
    if (configuration["ScopeFile"] is not { } scopeFile ||
        JsonSerializer.Deserialize<KnowledgeScope>(await File.ReadAllTextAsync(scopeFile)) is not { } scope)
    {
        Console.Error.WriteLine("Configure ScopeFile with the authorized source snapshot.");
        return 2;
    }
    // Knowledge M1 exposes only the compiled Knowledge module, not arbitrary prompt agents.
    if (Directory.EnumerateFiles(directory, "*.yaml").Any())
    {
        Console.Error.WriteLine("Knowledge M1 requires an empty prompt definitions directory.");
        return 2;
    }
    builder.Services.AddSingleton(scope);
    builder.Services.AddSingleton<IIntentRecognition, MafIntentRecognition>();
    builder.Services.AddSingleton<ICapabilityMatcher, MafCapabilityMatcher>();
    builder.Services.AddSingleton<AgentRouting>();
    using var host = builder.Build();
    if (host.Services.GetService<IChatClient>() is not { } client)
    {
        Console.Error.WriteLine("No authorized IChatClient binding. Configure OfflineResponses for the offline example.");
        return 2;
    }
    await host.StartAsync();
    try { return await RunAsync(host, client, directory); }
    finally { await host.StopAsync(); }
}
catch (OperationCanceledException) { return 130; }
catch (Exception error)
{
    Console.Error.WriteLine($"HOST_FAILED={error.GetType().Name}");
    return 2;
}

static async Task<int> RunAsync(IHost host, IChatClient client, string directory)
{
    var configuration = host.Services.GetRequiredService<IConfiguration>();
    var token = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
    var modules = configuration.GetSection("TrustedModulePaths").GetChildren().Select(x => x.Value ?? "").ToArray();
    var allowed = configuration.GetSection("AllowedCapabilities").GetChildren()
        .Select(x => x.Value ?? "").ToHashSet(StringComparer.Ordinal);
    var offline = client as OfflineChatClient;
    var before = offline?.Calls;
    var composition = await MafAgentComposition.ComposeAsync<KnowledgeResult>(directory, modules, host.Services, client,
        _ => default(KnowledgeResult), token);
    Console.WriteLine("COMPOSITION=" + (composition switch
    {
        AgentCompositionCompleted<KnowledgeResult> => "AgentCompositionCompleted",
        AgentCompositionFailed => "AgentCompositionFailed",
        AgentCompositionCancelled => "AgentCompositionCancelled",
        null => "InvalidResult"
    }));
    if (offline is not null)
        Console.WriteLine($"COMPOSITION_CALLS={offline.Calls - before}");
    if (composition.Value is not AgentCompositionCompleted<KnowledgeResult> snapshot)
        return composition.Value is AgentCompositionCancelled ? 130 : 2;

    var executors = snapshot.Executors;
    try
    {
        Console.WriteLine("OFFER=" + string.Join(",", executors.Select(e => e.Capability.Id).Order(StringComparer.Ordinal)));
        if (!configuration.GetValue<bool>("ListOnly"))
        {
            var processing = new AgentProcessing<KnowledgeResult>(host.Services.GetRequiredService<IIntentRecognition>(),
                host.Services.GetRequiredService<AgentRouting>(), executors,
                // Explicit allowlist and exact executor binding. Default: deny.
                (route, executor) => allowed.Contains(route.Capability.Id) &&
                    executors.Any(e => ReferenceEquals(e, executor) && ReferenceEquals(e.Capability, route.Capability)), []);
            var result = await processing.ProcessAsync(configuration["Input"], token);
            var status = result switch
            {
                InputMissing => "InputMissing", BlankInput => "BlankInput", IntentUnclear => "IntentUnclear",
                IntentRecognitionFailed => "IntentRecognitionFailed", RouteSelectionRequired => "RouteSelectionRequired",
                NoSuitableRoute => "NoSuitableRoute", RoutingFailed => "RoutingFailed", ExecutionDenied => "ExecutionDenied",
                ExecutionAuthorizationFailed => "ExecutionAuthorizationFailed", ExecutionCompleted<KnowledgeResult> => "ExecutionCompleted",
                ExecutionFailed => "ExecutionFailed", ProcessingCancelled => "ProcessingCancelled",
                ProcessingCoordinationFailed => "ProcessingCoordinationFailed", null => "InvalidResult"
            };
            Console.WriteLine("RESULT=" + status);
            if (result.Value is ExecutionCompleted<KnowledgeResult> completed)
            {
                // The Foundation rejects empty primary unions. Rendering never reinterprets a result.
                var output = completed.Output switch
                {
                    InformationNeedFulfilled value => JsonSerializer.Serialize(value),
                    InformationNeedPartiallyFulfilled value => JsonSerializer.Serialize(value),
                    InformationNeedNotFulfilled value => JsonSerializer.Serialize(value),
                    InformationNeedClarificationRequired value => JsonSerializer.Serialize(value),
                    null => ""
                };
                if (output.Length == 0) return 2;
                Console.WriteLine("OUTPUT_CASE=" + completed.Output.Value!.GetType().Name);
                Console.WriteLine("OUTPUT=" + output);
            }
            if (offline is not null)
                Console.WriteLine($"MODEL_FIXTURE_CALLS={offline.Calls}");
            if (result.Value is ProcessingCancelled) return 130;
            if (result.Value is not (ExecutionCompleted<KnowledgeResult> or NoSuitableRoute or ExecutionDenied or
                RouteSelectionRequired or InputMissing or BlankInput or IntentUnclear)) return 1;
        }
        else if (offline is not null)
            Console.WriteLine($"MODEL_FIXTURE_CALLS={offline.Calls}");

        return offline is not null && (offline.HasPendingResponses || offline.UnexpectedRequest || before != 0) ? 1 : 0;
    }
    finally
    {
        // Composition cleans up failures; this host owns successfully composed instances.
        foreach (var executor in executors.Reverse())
            if (executor is IAsyncDisposable asyncDisposable)
                await asyncDisposable.DisposeAsync();
            else if (executor is IDisposable disposable)
                disposable.Dispose();
    }
}
