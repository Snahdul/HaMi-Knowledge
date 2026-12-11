using HaMi.Knowledge.Contracts;
using HaMi.Agentic;
using HaMi.Agentic.Maf;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Text.Json;
using System.Collections.Immutable;
using System.Text.Json.Serialization;
using System.Runtime.Loader;
using Npgsql;

return await KnowledgeHost.RunOfflineAsync(args);

/// <summary>Runs a single request through the trusted Knowledge host.</summary>
public static class KnowledgeHost
{
    /// <summary>Uses the caller's explicitly selected native client for one request.</summary>
    /// <remarks>The caller retains ownership of the client. The host never selects a
    /// model or obtains provider credentials. Live effects require operator authorization.</remarks>
    public static Task<int> RunAsync(string[] args, IChatClient client) =>
        RunAsync(args, client, CancellationToken.None);

    /// <summary>Runs a request with an explicitly admitted client and caller cancellation token.</summary>
    /// <remarks>The caller retains ownership of its client and cancellation source.
    /// The host owns the linked source, lifecycle and successfully composed instances.
    /// Normal shutdown does not reinterpret an accepted processing result.</remarks>
    public static Task<int> RunAsync(string[] args, IChatClient client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(client);
        return RunCoreAsync(args, client, null, cancellationToken);
    }

    internal static Task<int> RunOfflineAsync(string[] args) =>
        RunCoreAsync(args, null, null, CancellationToken.None);

    // Only trusted in-process composition can supply a pre-admitted source view.
    // The configuration-based entry point uses the identical lifecycle and grant path.
    internal static Task<int> RunAdmittedAsync(string[] args, IChatClient client,
        SourceAdmission admission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(admission);
        return RunCoreAsync(args, client, admission, cancellationToken);
    }

    private static async Task<int> RunCoreAsync(string[] args, IChatClient? providedClient,
        SourceAdmission? providedAdmission, CancellationToken callerToken)
    {
        try
        {
            IHost host;
            bool knowledgeQuery;
            try
            {
                callerToken.ThrowIfCancellationRequested();
                // Host configuration is trusted application configuration, never the user's intent.
                var builder = Host.CreateApplicationBuilder(args);
                var configuration = builder.Configuration;
                var mode = configuration["Mode"];
                if (mode is not (null or "Agentic" or "KnowledgeQuery"))
                    return 2;
                knowledgeQuery = mode == "KnowledgeQuery";
                var directory = configuration["DefinitionsDirectory"];
                if (string.IsNullOrWhiteSpace(directory))
                {
                    Console.Error.WriteLine("Configure DefinitionsDirectory (an existing directory, possibly empty).");
                    return 2;
                }

                // A caller-supplied native provider and the offline script are mutually exclusive.
                // The operator owns the supplied client; no provider is inferred from configuration.
                if (providedClient is not null)
                {
                    if (configuration["OfflineResponses"] is not null) return 2;
                    builder.Services.AddSingleton<IChatClient>(providedClient);
                }
                else if (configuration["OfflineResponses"] is { } responsesFile)
                {
                    var responses = JsonSerializer.Deserialize<ScriptedResponse[]>(await File.ReadAllTextAsync(responsesFile, callerToken));
                    if (responses is null || responses.Any(r => r is null || r.Response is null))
                    {
                        Console.Error.WriteLine("Invalid offline response script.");
                        return 2;
                    }
                    builder.Services.AddSingleton<IChatClient>(_ => new OfflineChatClient(responses));
                }
                // Trusted source selection is configured before routing. Neither a user
                // question nor a provider response can choose the source or connection.
                var scopeFile = configuration["ScopeFile"];
                var databaseScopeFile = configuration["DatabaseScopeFile"];
                SourceAdmission admission;
                if (providedAdmission is not null)
                {
                    // A trusted admitted view and a configured source are mutually exclusive.
                    if (scopeFile is not null || databaseScopeFile is not null) return 2;
                    admission = providedAdmission;
                }
                else
                {
                    if ((scopeFile is null) == (databaseScopeFile is null))
                    {
                        Console.Error.WriteLine("Configure exactly one ScopeFile or DatabaseScopeFile.");
                        return 2;
                    }
                    var strict = new JsonSerializerOptions
                    {
                        AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
                        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
                    };
                    if (scopeFile is not null)
                    {
                        var scope = JsonSerializer.Deserialize<KnowledgeScope>(await File.ReadAllTextAsync(scopeFile, callerToken), strict);
                        if (scope is null || scope.Sources.IsDefault || scope.Sources.Any(s => s is null || s.Reference is null || s.Text is null))
                            return 2;
                        // Full-context fixture is intentionally not a second production retrieval
                        // engine. Only the same bounded native execution path consumes it.
                        admission = new(scope.Sources.Select(s => s.Reference).ToImmutableArray(), scope.ReferenceTime,
                            (_, _, token) => Task.FromResult<ContextProvisionResult>(token.IsCancellationRequested
                                ? new ContextProvisionCancelled() : ContextProvided.Create(JsonSerializer.Serialize(scope))));
                    }
                    else
                    {
                        var scope = JsonSerializer.Deserialize<DatabaseScope>(await File.ReadAllTextAsync(databaseScopeFile!, callerToken), strict);
                        if (scope is null || configuration.GetConnectionString("Knowledge") is not { } connection)
                            return 2;
                        var settings = new NpgsqlConnectionStringBuilder(connection);
                        if (settings.Database != "hami_knowledge" || settings.Username != "hami_knowledge_probe_reader" ||
                            settings.SslMode != SslMode.VerifyFull ||
                            !string.Equals(settings.Host, "db.home.millmann.net", StringComparison.OrdinalIgnoreCase) || settings.Port != 5432)
                            return 2;
                        settings.Pooling = false;
                        settings.Timeout = 10;
                        settings.CommandTimeout = 10;
                        // No connection is opened at composition; the adapter owns all effects.
                        admission = new(scope.Sources, scope.ReferenceTime,
                            (refs, intent, token) => PostgresRetrieval.ProvideAsync(settings.ConnectionString, refs, scope.ReferenceTime, intent.Input.Text, token));
                    }
                }
                // Knowledge M1 exposes only the compiled Knowledge module, not arbitrary prompt agents.
                if (Directory.EnumerateFiles(directory, "*.yaml").Any())
                {
                    Console.Error.WriteLine("Knowledge M1 requires an empty prompt definitions directory.");
                    return 2;
                }
                builder.Services.AddSingleton(admission);
                builder.Services.AddSingleton<IIntentRecognition, MafIntentRecognition>();
                builder.Services.AddSingleton<ICapabilityMatcher, MafCapabilityMatcher>();
                builder.Services.AddSingleton<AgentRouting>();
                callerToken.ThrowIfCancellationRequested();
                host = builder.Build();
            }
            catch (OperationCanceledException) when (callerToken.IsCancellationRequested)
            {
                return 130;
            }

            using (host)
            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken,
                host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping))
            {
                var token = linked.Token;
                var startAttempted = false;
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (host.Services.GetService<IChatClient>() is not { } client)
                    {
                        Console.Error.WriteLine("No authorized IChatClient binding. Supply OfflineResponses or an explicitly admitted native client.");
                        return 2;
                    }
                    startAttempted = true;
                    await host.StartAsync(token);
                    return await RunRequestAsync(host, client, knowledgeQuery, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return 130;
                }
                finally
                {
                    // Shutdown has its own native budget, not the cancelled request token.
                    if (startAttempted)
                        await host.StopAsync(CancellationToken.None);
                }
            }
        }
        catch (Exception error)
        {
            // Stop/dispose faults remain technical, even after a request cancellation.
            Console.Error.WriteLine($"HOST_FAILED={error.GetType().Name}");
            return 2;
        }
    }

    private static async Task<int> RunRequestAsync(IHost host, IChatClient client, bool knowledgeQuery,
        CancellationToken token)
    {
        var configuration = host.Services.GetRequiredService<IConfiguration>();
        var modules = configuration.GetSection("TrustedModulePaths").GetChildren().Select(x => x.Value ?? "").ToArray();
        var allowed = configuration.GetSection("AllowedCapabilities").GetChildren()
            .Select(x => x.Value ?? "").ToHashSet(StringComparer.Ordinal);
        var offline = client as OfflineChatClient;
        var before = offline?.Calls;
        var admission = host.Services.GetRequiredService<SourceAdmission>();
        var composition = await ComposeKnowledgeAsync(modules, admission, client, token);
        IReadOnlyList<IAgentExecution<KnowledgeResult>> executors =
            composition.Value is AgentCompositionCompleted<KnowledgeResult> snapshot ? snapshot.Executors : [];
        try
        {
            Console.WriteLine("COMPOSITION=" + (composition switch
            {
                AgentCompositionCompleted<KnowledgeResult> => "AgentCompositionCompleted",
                AgentCompositionFailed => "AgentCompositionFailed",
                AgentCompositionCancelled => "AgentCompositionCancelled",
                null => "InvalidResult"
            }));
            if (offline is not null)
                Console.WriteLine($"COMPOSITION_CALLS={offline.Calls - before}");
            if (composition.Value is not AgentCompositionCompleted<KnowledgeResult>)
                return composition.Value is AgentCompositionCancelled ? 130 : 2;

            // Ownership has transferred even if cancellation arrived during composition.
            token.ThrowIfCancellationRequested();
            Console.WriteLine("OFFER=" + string.Join(",", executors.Select(e => e.Capability.Id).Order(StringComparer.Ordinal)));
            if (!configuration.GetValue<bool>("ListOnly"))
            {
                var input = configuration["Input"];
                IIntentRecognition recognition;
                AgentRouting routing;
                if (knowledgeQuery)
                {
                    // The mode declares the operation; trusted composition supplies its actual capability.
                    var selected = executors.Select(e => e.Capability).SingleOrDefault(c => c.Id == "knowledge");
                    var declaration = new DeclaredKnowledgeQuery(input, selected);
                    recognition = declaration;
                    routing = new AgentRouting(declaration);
                }
                else
                {
                    recognition = host.Services.GetRequiredService<IIntentRecognition>();
                    routing = host.Services.GetRequiredService<AgentRouting>();
                }
                var processing = new AgentProcessing<KnowledgeResult>(recognition, routing, executors,
                    // Explicit allowlist and exact executor binding. Default: deny.
                    (route, executor) => allowed.Contains(route.Capability.Id) &&
                        executors.Any(e => ReferenceEquals(e, executor) && ReferenceEquals(e.Capability, route.Capability)), []);
                var result = await processing.ProcessAsync(input, token);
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
            await DisposeExecutorsAsync(executors.Reverse());
        }
    }

    // Cleanup faults must not be interpreted as cancellation of an accepted request.
    private static async Task DisposeExecutorsAsync(IEnumerable<IAgentExecution<KnowledgeResult>> executors)
    {
        List<Exception> failures = [];
        foreach (var executor in executors)
        {
            try
            {
                if (executor is IAsyncDisposable asyncDisposable)
                    await asyncDisposable.DisposeAsync();
                else if (executor is IDisposable disposable)
                    disposable.Dispose();
            }
            catch (Exception error)
            {
                Console.Error.WriteLine($"EXECUTOR_DISPOSAL_FAILED={error.GetType().Name}");
                failures.Add(error);
            }
        }
        if (failures.Count != 0)
            throw new AggregateException("Executor cleanup failed.", failures);
    }

    private static async Task<AgentCompositionResult<KnowledgeResult>> ComposeKnowledgeAsync(string[] modules,
        SourceAdmission admission, IChatClient client, CancellationToken token)
    {
        if (token.IsCancellationRequested) return new AgentCompositionCancelled();
        if (modules.Length == 0) return AgentCompositionCompleted<KnowledgeResult>.Create([]);
        // Explicit Knowledge-specific admission of the single trusted DLL. The Foundation's
        // general discovery admits concrete executor classes, not static factories.
        // Use the runtime loader and a typed delegate; do not activate a legacy
        // executor, generate an inner grant or implement a second agent pipeline.
        if (modules.Length != 1 || !Path.IsPathFullyQualified(modules[0]) ||
            !Path.GetExtension(modules[0]).Equals(".dll", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(modules[0]))
            return new AgentCompositionFailed("module-admission", "");
        IAgentExecution<KnowledgeResult>? owned = null;
        try
        {
            var path = Path.GetFullPath(modules[0]);
            var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            if (!string.Equals(assembly.Location, path,
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                assembly.GetName().Name != "HaMi.Knowledge" ||
                assembly.GetType("HaMi.Knowledge.KnowledgeExecution") is not { } type)
                return new AgentCompositionFailed("knowledge-module", "");
            var factory = type.GetMethod("CreateWithContext", [
                typeof(ImmutableArray<SourceReference>), typeof(DateTimeOffset), typeof(IChatClient),
                typeof(Func<ImmutableArray<SourceReference>, IntentRecognized, CancellationToken, Task<ContextProvisionResult>>)])
                ?.CreateDelegate<Func<ImmutableArray<SourceReference>, DateTimeOffset, IChatClient,
                    Func<ImmutableArray<SourceReference>, IntentRecognized, CancellationToken, Task<ContextProvisionResult>>,
                    IAgentExecution<KnowledgeResult>>>();
            if (factory is null) return new AgentCompositionFailed("knowledge-factory", "");
            token.ThrowIfCancellationRequested();
            owned = factory(admission.Sources, admission.ReferenceTime, client, admission.Provide);
            if (owned is not MafAgentExecution<KnowledgeResult> || owned.Capability.Id != "knowledge")
                return new AgentCompositionFailed("knowledge-factory", "");
            if (token.IsCancellationRequested) return new AgentCompositionCancelled();
            var completed = AgentCompositionCompleted<KnowledgeResult>.Create([owned]);
            owned = null; // Only a completed composition transfers ownership.
            return completed;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new AgentCompositionCancelled();
        }
        catch (Exception)
        {
            return new AgentCompositionFailed("knowledge-module", "");
        }
        finally
        {
            if (owned is not null)
                await DisposeExecutorsAsync([owned]);
        }
    }
}

internal sealed record DatabaseScope(ImmutableArray<SourceReference> Sources, DateTimeOffset ReferenceTime);
internal sealed record SourceAdmission(ImmutableArray<SourceReference> Sources, DateTimeOffset ReferenceTime,
    Func<ImmutableArray<SourceReference>, IntentRecognized, CancellationToken, Task<ContextProvisionResult>> Provide);
