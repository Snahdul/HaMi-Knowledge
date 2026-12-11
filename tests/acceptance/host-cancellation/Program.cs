using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;
using HaMi.Agentic;
using HaMi.Agentic.Maf;
using HaMi.Knowledge.Contracts;
using Microsoft.Extensions.AI;

// Independent product-host probe. The actual trusted module and MAF executor
// must acquire the callback after a grant. No model or DB transport is used.
if (args.Length != 3 || args[2] is not ("suite" or "signal" or "control")) return 2;
var hostType = typeof(KnowledgeHost);
var publicRun = hostType.GetMethod("RunAsync", BindingFlags.Public | BindingFlags.Static,
    [typeof(string[]), typeof(IChatClient), typeof(CancellationToken)]);
var admissionType = hostType.Assembly.GetType("SourceAdmission");
var admittedRun = admissionType is null ? null : hostType.GetMethod("RunAdmittedAsync",
    BindingFlags.NonPublic | BindingFlags.Static,
    [typeof(string[]), typeof(IChatClient), admissionType, typeof(CancellationToken)]);
var api = publicRun?.ReturnType == typeof(Task<int>);
var seam = admissionType is { IsNotPublic: true } && admittedRun is { IsAssembly: true } && admittedRun.ReturnType == typeof(Task<int>);
Console.WriteLine("C00-PUBLIC-CALLER-TOKEN=" + (api ? "PASS" : "RED"));
Console.WriteLine("C01-INTERNAL-ADMISSION=" + (seam ? "PASS" : "RED"));
if ((!api || !seam) && args[2]!="control")
{
    Console.WriteLine("BEHAVIOR=NOT_RUN_API_MISSING");
    return 3;
}
var module = Path.GetFullPath(args[0]);
var work = Path.GetFullPath(args[1]);
if (Directory.Exists(work)) return 2;
Directory.CreateDirectory(work);
var definitions = Path.Combine(work, "definitions");
Directory.CreateDirectory(definitions);
const string question = "Welchen Port hat Lumen?";
var time = new DateTimeOffset(2026,12,11,0,0,0,TimeSpan.Zero);
var reference = new SourceReference("lumen","v2","probe:lumen/v2");
var refs = ImmutableArray.Create(reference);
var scope = new KnowledgeScope([new(reference,"Lumen hat Port 4711.")],time);
var scopePath = Path.Combine(work,"scope.json");
File.WriteAllText(scopePath,JsonSerializer.Serialize(scope));
string[] HostArgs(string mode, bool allow) =>
    ["--Mode",mode,"--DefinitionsDirectory",definitions,"--TrustedModulePaths:0",module,"--Input",question,
    ..(allow ? new[]{"--AllowedCapabilities:0","knowledge"} : Array.Empty<string>())];
Task<int> CallPublic(string[] input,IChatClient client,CancellationToken token) =>
    (Task<int>)publicRun!.Invoke(null,[input,client,token])!;
Task<int> CallAdmitted(string mode,bool allow,IChatClient client,Acquisition acquisition,CancellationToken token)
{
    Func<ImmutableArray<SourceReference>,IntentRecognized,CancellationToken,Task<ContextProvisionResult>> callback = acquisition.Provide;
    var admission=Activator.CreateInstance(admissionType!,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,
        null,[refs,time,callback],null)!;
    return (Task<int>)admittedRun!.Invoke(null,[HostArgs(mode,allow),client,admission,token])!;
}
var passed=0;
var failed=0;
async Task Check(string name,Func<Task<bool>> test)
{
    bool ok;
    try { ok=await test(); }
    catch(TimeoutException) { Console.WriteLine(name+"=WATCHDOG_STOP");throw; }
    catch(Exception e) { Console.WriteLine(name+" exception="+e.GetType().Name);ok=false; }
    Console.WriteLine(name+"="+(ok?"PASS":"FAIL"));
    if(ok)passed++;else failed++;
}
async Task<(int Exit,string Output)> Capture(Func<Task<int>> run)
{
    var original=Console.Out;
    using var buffer=new StringWriter();
    try { Console.SetOut(buffer);return (await run(),buffer.ToString()); }
    finally { Console.SetOut(original); }
}
bool ExactResult(string output,string status,bool hasOutput=false) =>
    output.Split('\n').Select(x=>x.TrimEnd('\r')).Count(x=>x=="RESULT="+status)==1 &&
    output.Split('\n').Count(x=>x.StartsWith("RESULT=",StringComparison.Ordinal))==1 &&
    output.Split('\n').Count(x=>x.StartsWith("OUTPUT=",StringComparison.Ordinal))==(hasOutput?1:0);
async Task<bool> CancelDuring(string mode,bool signal)
{
    using var cts=new CancellationTokenSource();
    using var client=new FixtureClient(mode);
    var acquisition=new Acquisition(refs,question,scope,"block",signal);
    var observed=await Capture(async ()=>
    {
        var running=CallAdmitted(mode,true,client,acquisition,cts.Token);
        await acquisition.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        if(!signal)cts.Cancel();
        return await running.WaitAsync(TimeSpan.FromSeconds(10));
    });
    Console.WriteLine($"TRACE mode={mode} starts={acquisition.Starts} completions={acquisition.Completions} releases={acquisition.Releases} cancelled={acquisition.CancelObserved} calls={client.Calls} disposals={client.Disposals} exit={observed.Exit}");
    File.WriteAllText(Path.Combine(work,mode+"-cancel.log"),observed.Output);
    return observed.Exit==130 && ExactResult(observed.Output,"ProcessingCancelled") &&
        acquisition.Starts==1 && acquisition.Completions==0 && acquisition.Releases==1 &&
        acquisition.CancelObserved && acquisition.BindingCorrect && !client.Invalid &&
        client.Calls==(mode=="Agentic"?2:0) && client.Disposals==0 &&
        (!signal || !cts.IsCancellationRequested);
}
if(args[2]=="control")
{
    foreach(var mode in new[]{"KnowledgeQuery","Agentic"})
        await Check("C-FIXTURE-"+mode,async ()=>
        {
            using var client=new FixtureClient(mode);
            var observed=await Capture(()=>KnowledgeHost.RunAsync([..HostArgs(mode,true),"--ScopeFile",scopePath],client));
            return observed.Exit==0&&ExactResult(observed.Output,"ExecutionCompleted",true)&&
                observed.Output.Contains("OUTPUT_CASE=InformationNeedFulfilled")&&observed.Output.Contains("4711")&&
                client.Calls==(mode=="Agentic"?3:1)&&!client.Invalid&&client.Disposals==0;
        });
    return failed==0?0:1;
}
if(args[2]=="signal")
{
    await Check("C08-HOST-STOP",()=>CancelDuring("KnowledgeQuery",true));
    return failed==0?0:1;
}
await Check("C02-PRE-CANCEL",async ()=>
{
    using var cts=new CancellationTokenSource();cts.Cancel();
    using var client=new FixtureClient("KnowledgeQuery");
    var observed=await Capture(()=>CallPublic(["--ScopeFile",Path.Combine(work,"does-not-exist")],client,cts.Token));
    return observed.Exit==130 && client.Calls==0 && client.Disposals==0 &&
        !observed.Output.Contains("COMPOSITION=") && !observed.Output.Contains("OUTPUT=");
});
await Check("C03-DIRECT-CALLER-CANCEL",()=>CancelDuring("KnowledgeQuery",false));
await Check("C04-AGENTIC-CALLER-CANCEL",()=>CancelDuring("Agentic",false));
await Check("C05-DENIED",async ()=>
{
    using var client=new FixtureClient("KnowledgeQuery");
    var acq=new Acquisition(refs,question,scope,"complete",false);
    var observed=await Capture(()=>CallAdmitted("KnowledgeQuery",false,client,acq,CancellationToken.None));
    return observed.Exit==0 && ExactResult(observed.Output,"ExecutionDenied") &&
        acq.Starts==0 && client.Calls==0 && client.Disposals==0;
});
await Check("C06-POSITIVE-ACQUISITION",async ()=>
{
    using var client=new FixtureClient("KnowledgeQuery");
    var acq=new Acquisition(refs,question,scope,"complete",false);
    var observed=await Capture(()=>CallAdmitted("KnowledgeQuery",true,client,acq,CancellationToken.None));
    return observed.Exit==0 && ExactResult(observed.Output,"ExecutionCompleted",true) &&
        observed.Output.Contains("OUTPUT_CASE=InformationNeedFulfilled") && observed.Output.Contains("4711") &&
        acq.Starts==1 && acq.Completions==1 && acq.Releases==1 && acq.BindingCorrect &&
        client.Calls==1 && client.Disposals==0 && !client.Invalid;
});
await Check("C07-FOREIGN-RETRIEVAL-OCE",async ()=>
{
    using var client=new FixtureClient("KnowledgeQuery");
    var acq=new Acquisition(refs,question,scope,"foreign",false);
    var observed=await Capture(()=>CallAdmitted("KnowledgeQuery",true,client,acq,CancellationToken.None));
    return observed.Exit==1 && ExactResult(observed.Output,"ExecutionFailed") &&
        acq.Starts==1 && acq.Completions==0 && acq.Releases==1 && !acq.CancelObserved &&
        client.Calls==0 && client.Disposals==0;
});
await Check("C09-PUBLIC-REGULAR",async ()=>
{
    using var client=new FixtureClient("KnowledgeQuery");
    var observed=await Capture(()=>CallPublic([..HostArgs("KnowledgeQuery",true),"--ScopeFile",scopePath],client,CancellationToken.None));
    return observed.Exit==0 && ExactResult(observed.Output,"ExecutionCompleted",true) &&
        client.Calls==1 && client.Disposals==0 && !client.Invalid;
});
await Check("C10-LATE-CALLER-CANCEL",async ()=>
{
    using var cts=new CancellationTokenSource();
    using var client=new FixtureClient("KnowledgeQuery");
    var original=Console.Out;
    using var writer=new AcceptanceWriter(cts);
    int exit;
    try
    {
        Console.SetOut(writer);
        exit=await CallPublic([..HostArgs("KnowledgeQuery",true),"--ScopeFile",scopePath],client,cts.Token);
    }
    finally { Console.SetOut(original); }
    return exit==0&&writer.CancelledOnOutput&&cts.IsCancellationRequested&&
        ExactResult(writer.ToString(),"ExecutionCompleted",true)&&client.Calls==1&&client.Disposals==0;
});
await Check("C11-IN-FLIGHT-MODEL-CANCEL",async ()=>
{
    using var cts=new CancellationTokenSource();
    using var client=new FixtureClient("KnowledgeQuery","block");
    var observed=await Capture(async ()=>
    {
        var running=CallPublic([..HostArgs("KnowledgeQuery",true),"--ScopeFile",scopePath],client,cts.Token);
        await client.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        cts.Cancel();
        return await running.WaitAsync(TimeSpan.FromSeconds(10));
    });
    return observed.Exit==130&&ExactResult(observed.Output,"ProcessingCancelled")&&
        client.Calls==1&&client.CancelObserved&&client.Disposals==0&&!client.Invalid;
});
await Check("C12-FOREIGN-MODEL-OCE",async ()=>
{
    using var client=new FixtureClient("KnowledgeQuery","foreign");
    var observed=await Capture(()=>CallPublic([..HostArgs("KnowledgeQuery",true),"--ScopeFile",scopePath],client,CancellationToken.None));
    return observed.Exit==1&&ExactResult(observed.Output,"ExecutionFailed")&&client.Calls==1&&
        !client.CancelObserved&&client.Disposals==0&&!client.Invalid;
});
Console.WriteLine($"TOTAL={passed+failed} PASS={passed} FAIL={failed}");
return failed==0?0:1;

sealed class Acquisition(ImmutableArray<SourceReference> expected,string question,KnowledgeScope scope,string behavior,bool signal)
{
    public TaskCompletionSource Entered {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource gate {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Starts,Completions,Releases;
    public bool BindingCorrect,CancelObserved;
    public async Task<ContextProvisionResult> Provide(ImmutableArray<SourceReference> refs,IntentRecognized intent,CancellationToken token)
    {
        Interlocked.Increment(ref Starts);
        BindingCorrect=refs.SequenceEqual(expected)&&intent.Input.Text==question;
        try
        {
            Entered.TrySetResult();
            if(signal) { Console.Error.WriteLine("RETRIEVAL_ENTERED");Console.Error.Flush(); }
            if(behavior=="block") await gate.Task.WaitAsync(token);
            if(behavior=="foreign") throw new OperationCanceledException(new CancellationToken(true));
            Interlocked.Increment(ref Completions);
            return ContextProvided.Create(JsonSerializer.Serialize(scope));
        }
        catch(OperationCanceledException)
        {
            CancelObserved=token.IsCancellationRequested;
            throw;
        }
        finally { Interlocked.Increment(ref Releases); }
    }
}

sealed class AcceptanceWriter(CancellationTokenSource caller):StringWriter
{
    public bool CancelledOnOutput {get;private set;}
    public override void WriteLine(string? value)
    {
        base.WriteLine(value);
        if(value?.StartsWith("OUTPUT=",StringComparison.Ordinal)==true)
        {
            CancelledOnOutput=true;
            caller.Cancel();
        }
    }
}

sealed class FixtureClient(string mode,string behavior="complete"):IChatClient
{
    public int Calls,Disposals;
    public bool Invalid,CancelObserved;
    public TaskCompletionSource Entered {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource gate {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,CancellationToken cancellationToken=default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var n=Interlocked.Increment(ref Calls);
        if(options?.Tools?.Count>0 || options?.ResponseFormat is not ChatResponseFormatJson { Schema:not null })
            Invalid=true;
        var response=(mode,n) switch
        {
            ("Agentic",1)=>"""{"recognized":true,"goal":"Welchen Port hat Lumen?"}""",
            ("Agentic",2)=>"""{"suitableCandidates":["knowledge"]}""",
            ("KnowledgeQuery",1) or ("Agentic",3)=>"""{"Need":"Determined","Parts":[{"Assessment":"Fulfilled","Description":"Port","Sources":[],"Statements":[{"Text":"Lumen hat Port 4711.","Kind":0,"Evidence":["P1"]}]}]}""",
            _=> ""
        };
        if(response.Length==0)Invalid=true;
        Entered.TrySetResult();
        try
        {
            if(behavior=="block") await gate.Task.WaitAsync(cancellationToken);
            if(behavior=="foreign") throw new OperationCanceledException(new CancellationToken(true));
            return new ChatResponse(new ChatMessage(ChatRole.Assistant,response)){FinishReason=ChatFinishReason.Stop};
        }
        catch(OperationCanceledException)
        {
            CancelObserved=cancellationToken.IsCancellationRequested;
            throw;
        }
    }
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,CancellationToken cancellationToken=default)
    { Invalid=true;throw new NotSupportedException(); }
    public object? GetService(Type serviceType,object? serviceKey=null)=>serviceKey is null && serviceType.IsInstanceOfType(this)?this:null;
    public void Dispose()=>Interlocked.Increment(ref Disposals);
}
