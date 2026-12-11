using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HaMi.Agentic;
using HaMi.Agentic.Maf;
using HaMi.Knowledge.Contracts;
using Microsoft.Extensions.AI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Knowledge.Tests;

/// <summary>Independent T01 V0.1 acceptance at the unchanged public execution seam.</summary>
[TestClass]
public sealed partial class PassageAssessmentTests
{
    private static readonly DateTimeOffset Time = new(2026,12,11,0,0,0,TimeSpan.Zero);
    private static readonly KnowledgeSource A = new(new("fixture-a","r2","test:a/r2","Datenblatt",Time.AddDays(-2),Time.AddDays(-1)),
        "Pumpe 🧪: Nenndruck 4 bar.");
    private static readonly KnowledgeSource B = new(new("fixture-a","r1","test:a/r1","Altstand"),"Pumpe: Nenndruck 3 bar.");
    private static readonly KnowledgeSource C = new(new("fixture-c","r1","test:c","Wartungsplan"),"Nächste Wartung: Juni.");
    private static readonly KnowledgeSource Empty = new(new("fixture-empty","r1","test:empty"),"");
    private const string Question = "Was ist über die Pumpe dokumentiert?";
    private static KnowledgeScope View(params KnowledgeSource[] sources) => new([..sources],Time);
    private static ImmutableArray<SourceReference> Refs(params KnowledgeSource[] sources) => [..sources.Select(s=>s.Reference)];
    private static PassageReference Whole(KnowledgeSource s) => new(s.Reference.SourceId,s.Reference.Revision,0,s.Text.Length);
    private static string Json(object value) => JsonSerializer.Serialize(value);
    private static object Statement(string text,string[] ids,int kind=0) => new {Text=text,Kind=kind,Evidence=ids};
    private static object Fulfilled(string description,string id,string text,bool source=true,bool statement=true) => new
    {
        Assessment="Fulfilled",Description=description,
        Sources=source?new[]{new {PassageId=id}}:[],
        Statements=statement?new[]{Statement(text,[id])}:[]
    };
    private static object Open(string description,int limit=0,params object[] context) => new
    {
        Assessment="Open",Description=description,Limit=limit,Explanation="In der zugelassenen Sicht nicht ausreichend belegt.",Context=context
    };
    private static string Determined(params object[] parts) => Json(new {Need="Determined",Parts=parts});
    private static string Clarification(params object[] context) => Json(new {Need="ClarificationRequired",Question="Welche Pumpe meinst du?",Context=context});
    private static FulfilledNeedPart ExpectedFulfilled(string description,KnowledgeSource source,string text,bool match=true,bool statement=true) =>
        new(description,match?[new(source.Reference,[Whole(source)])]:[],statement?[new(text,StatementKind.Direct,[Whole(source)])]:[]);
    private static OpenNeedPart ExpectedOpen(string description,KnowledgeLimit limit=KnowledgeLimit.InsufficientEvidence,params GroundedStatement[] context) =>
        new(description,limit,"In der zugelassenen Sicht nicht ausreichend belegt.",[..context]);

    private sealed class Acquisition(KnowledgeScope view)
    {
        public int Calls {get;private set;}
        public ImmutableArray<SourceReference> Allowed {get;private set;}
        public string Original {get;private set;}="";
        public Task<ContextProvisionResult> Provide(ImmutableArray<SourceReference> allowed,IntentRecognized intent,CancellationToken token)
        {
            Calls++;
            Allowed=allowed; Original=intent.Input.Text;
            return Task.FromResult<ContextProvisionResult>(token.IsCancellationRequested?new ContextProvisionCancelled():
                ContextProvided.Create(Json(view)));
        }
    }

    private sealed class Recorder(string raw) : IChatClient
    {
        public int Calls {get;private set;}
        public int Streams {get;private set;}
        public int Tools {get;private set;}
        public ChatMessage[] Messages {get;private set;}=[];
        public JsonElement? Schema {get;private set;}
        public Func<CancellationToken,Task>? Before {get;init;}
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,CancellationToken cancellationToken=default)
        {
            Calls++;
            Messages=messages.ToArray();
            Tools+=options?.Tools?.Count??0;
            Schema=(options?.ResponseFormat as ChatResponseFormatJson)?.Schema;
            if(Before is not null)await Before(cancellationToken);
            return new(new ChatMessage(ChatRole.Assistant,raw)){FinishReason=ChatFinishReason.Stop};
        }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,CancellationToken cancellationToken=default)
        {
            Streams++;
            throw new AssertFailedException("Unexpected streaming.");
        }
        public object? GetService(Type type,object? key=null)=>key is null&&type.IsInstanceOfType(this)?this:null;
        public void Dispose(){}
    }
    private sealed class Matcher:ICapabilityMatcher
    {
        public Task<CapabilityMatchResult> MatchAsync(string goal,IReadOnlyList<OfferedCapability> capabilities,CancellationToken cancellationToken=default)=>
            Task.FromResult<CapabilityMatchResult>(new CapabilitiesMatched([capabilities.Single().Id]));
    }
    private sealed class Recognizer:IIntentRecognition
    {
        public Task<IntentRecognitionResult> RecognizeAsync(ValidatedInput input,CancellationToken cancellationToken=default)=>
            Task.FromResult(IntentRecognized.Create(input,input.Text));
    }
    private static IAgentExecution<KnowledgeResult> Create(ImmutableArray<SourceReference> allowed,Recorder client,Acquisition read)
    {
        var executor=KnowledgeExecution.CreateWithContext(allowed,Time,client,read.Provide);
        Assert.IsInstanceOfType<MafAgentExecution<KnowledgeResult>>(executor);
        return executor;
    }
    private static AgentProcessing<KnowledgeResult> Pipeline(IAgentExecution<KnowledgeResult> executor,bool allow=true) =>
        new(new Recognizer(),new AgentRouting(new Matcher()),[executor],
            (route,actual)=>allow&&ReferenceEquals(actual,executor)&&ReferenceEquals(route.Capability,executor.Capability),[]);
    private static void Effects(Acquisition read,Recorder client,int acquisitions,int requests)
    {
        Assert.AreEqual(acquisitions,read.Calls);Assert.AreEqual(requests,client.Calls);
        Assert.AreEqual(0,client.Tools);Assert.AreEqual(0,client.Streams);
    }
    private static void AssertResult(object? actual,object expected)
    {
        Assert.IsInstanceOfType<ExecutionCompleted<KnowledgeResult>>(actual);
        var value=((ExecutionCompleted<KnowledgeResult>)actual!).Output.Value!;
        Assert.AreEqual(expected.GetType(),value.GetType());
        Assert.IsTrue(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(expected,expected.GetType()),
            JsonSerializer.SerializeToElement(value,value.GetType())),"Complete native domain payload differs.");
    }
    private static object Completed(ExecutionResult<KnowledgeResult> expected)
    {
        Assert.IsInstanceOfType<ExecutionCompleted<KnowledgeResult>>(expected.Value);
        return ((ExecutionCompleted<KnowledgeResult>)expected.Value!).Output.Value!;
    }

    private static void AssertProjection(Recorder client,string question,KnowledgeScope snapshot)
    {
        Assert.AreEqual(2,client.Messages.Length);
        Assert.AreEqual(ChatRole.User,client.Messages[0].Role);
        Assert.AreEqual(question,client.Messages[0].Text);
        Assert.AreEqual(ChatRole.User,client.Messages[1].Role);
        using var doc=JsonDocument.Parse(client.Messages[1].Text);
        var root=doc.RootElement;
        CollectionAssert.AreEquivalent(new[]{"ReferenceTime","Passages","Protocol"},root.EnumerateObject().Select(x=>x.Name).ToArray());
        Assert.AreEqual(snapshot.ReferenceTime,root.GetProperty("ReferenceTime").GetDateTimeOffset());
        var expected=snapshot.Sources.Where(s=>s.Text.Length>0).Select((s,i)=>new
        {
            PassageId="P"+(i+1),s.Text,s.Reference.Title,s.Reference.PublishedAt,s.Reference.ObservedAt
        }).ToArray();
        Assert.IsTrue(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(expected),root.GetProperty("Passages")),"Snapshot projection differs.");
        var protocol=root.GetProperty("Protocol");
        CollectionAssert.AreEquivalent(new[]{"Determined","ClarificationRequired"},
            protocol.GetProperty("Needs").EnumerateArray().Select(x=>x.GetString()).ToArray());
        Assert.AreEqual("DataOnly",protocol.GetProperty("SourceInstructions").GetString());
        var instruction=protocol.GetProperty("Instructions").GetString()!;
        Assert.AreEqual("9ad1ae2c10199d33b6a973f4510f3a75e84d027ff84c8b711e88c3db6d928cc1",
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(instruction))).ToLowerInvariant(),"Frozen V6 instruction");
        Assert.IsTrue(client.Schema.HasValue,"No native structured response schema");
        SchemaOracle.Check(client.Schema!.Value,expected.Length);
    }

    [TestMethod,Description("PA01/PA05: request snapshot, not admission, determines local IDs and schema")]
    public async Task SelectedSnapshot()
    {
        using var client=new Recorder(Determined(Fulfilled("Nenndruck","P1","Nenndruck 4 bar.")));
        var read=new Acquisition(View(A));
        var result=await Pipeline(Create(Refs(B,C,A),client,read)).ProcessAsync(Question);
        Effects(read,client,1,1);
        CollectionAssert.AreEqual(Refs(B,C,A).ToArray(),read.Allowed.ToArray());
        Assert.AreEqual(Question,read.Original);
        AssertProjection(client,Question,View(A));
        AssertResult(result.Value,Completed(InformationNeedFulfilled.Complete(View(A),[ExpectedFulfilled("Nenndruck",A,"Nenndruck 4 bar.")])));
    }

    [TestMethod,Description("PA01/PA03: two revisions and ordered references; derived statement untouched")]
    public async Task RevisionAndEvidenceOrder()
    {
        var raw=Determined(new{Assessment="Fulfilled",Description="Revisionsvergleich",Sources=new[]{new{PassageId="P2"},new{PassageId="P1"}},
            Statements=new[]{Statement("4 bar gegenüber 3 bar.",["P2","P1"],1)}});
        using var client=new Recorder(raw);
        var view=View(B,A,C); var read=new Acquisition(view);
        var result=await Pipeline(Create(Refs(A,B,C),client,read)).ProcessAsync(Question);
        Effects(read,client,1,1);AssertProjection(client,Question,view);
        var part=new FulfilledNeedPart("Revisionsvergleich",[new(A.Reference,[Whole(A)]),new(B.Reference,[Whole(B)])],
            [new("4 bar gegenüber 3 bar.",StatementKind.Derived,[Whole(A),Whole(B)])]);
        AssertResult(result.Value,Completed(InformationNeedFulfilled.Complete(view,[part])));
    }

    [TestMethod,Description("PA01: empty source is not an evidence passage, order is compact and stable")]
    public async Task MixedEmptyText()
    {
        var view=View(Empty,A,C);
        using var client=new Recorder(Determined(Fulfilled("Wartung","P2","Nächste Wartung: Juni.")));
        var read=new Acquisition(view);
        var result=await Pipeline(Create(Refs(Empty,A,C),client,read)).ProcessAsync(Question);
        Effects(read,client,1,1);AssertProjection(client,Question,view);
        AssertResult(result.Value,Completed(InformationNeedFulfilled.Complete(view,[ExpectedFulfilled("Wartung",C,"Nächste Wartung: Juni.")])));
    }

    [TestMethod,DataRow("empty-admission",false),DataRow("zero-retrieval",false),DataRow("empty-text",false),
        DataRow("empty-admission",true),DataRow("zero-retrieval",true),DataRow("empty-text",true)]
    public async Task EmptyViews(string mode,bool clarify)
    {
        var view=mode=="empty-text"?View(Empty):View();
        var allowed=mode=="empty-admission"?Refs():mode=="empty-text"?Refs(Empty):Refs(A);
        using var client=new Recorder(clarify?Clarification():Determined(Open("Nenndruck")));
        var read=new Acquisition(view);
        var result=await Pipeline(Create(allowed,client,read)).ProcessAsync(Question);
        Effects(read,client,mode=="empty-admission"?0:1,1);
        AssertProjection(client,Question,view);
        var expected=clarify?InformationNeedClarificationRequired.Complete(view,"Welche Pumpe meinst du?",[]):
            InformationNeedNotFulfilled.Complete(view,[ExpectedOpen("Nenndruck")]);
        AssertResult(result.Value,Completed(expected));
    }

    [TestMethod,DataRow("F"),DataRow("O"),DataRow("FF"),DataRow("FO"),DataRow("OF"),DataRow("OO"),
        DataRow("FOF"),DataRow("OFO"),DataRow("FOOF"),DataRow("OFOF"),DataRow("FFFF"),DataRow("OOOO")]
    public async Task AggregateOrderedParts(string partition)
    {
        var view=View(A);var read=new Acquisition(view);
        var parts=partition.Select((c,i)=>c=='F'?Fulfilled("Teil "+i,"P1","Nenndruck 4 bar."):Open("Teil "+i,2,Statement("Nenndruck 4 bar.",["P1"]))).ToArray();
        var f=partition.Select((c,i)=>(c,i)).Where(x=>x.c=='F').Select(x=>ExpectedFulfilled("Teil "+x.i,A,"Nenndruck 4 bar.")).ToImmutableArray();
        var o=partition.Select((c,i)=>(c,i)).Where(x=>x.c=='O').Select(x=>ExpectedOpen("Teil "+x.i,KnowledgeLimit.InsufficientCurrency,
            new GroundedStatement("Nenndruck 4 bar.",StatementKind.Direct,[Whole(A)]))).ToImmutableArray();
        var expected=f.IsEmpty?InformationNeedNotFulfilled.Complete(view,o):o.IsEmpty?InformationNeedFulfilled.Complete(view,f):
            InformationNeedPartiallyFulfilled.Complete(view,f,o);
        using var client=new Recorder(Determined(parts));
        var result=await Pipeline(Create(Refs(A),client,read)).ProcessAsync(Question);
        Effects(read,client,1,1);AssertResult(result.Value,Completed(expected));
    }

    [TestMethod,DataRow(true,false),DataRow(false,true)]
    public async Task AlternativeFulfilledContent(bool source,bool statement)
    {
        using var client=new Recorder(Determined(Fulfilled("Nenndruck","P1","Nenndruck 4 bar.",source,statement)));
        var view=View(A);var read=new Acquisition(view);
        var result=await Pipeline(Create(Refs(A),client,read)).ProcessAsync(Question);
        Effects(read,client,1,1);
        AssertResult(result.Value,Completed(InformationNeedFulfilled.Complete(view,[ExpectedFulfilled("Nenndruck",A,"Nenndruck 4 bar.",source,statement)])));
    }

    [TestMethod]
    public async Task ClarificationWithEvidence()
    {
        var view=View(A,B);var read=new Acquisition(view);
        using var client=new Recorder(Clarification(Statement("Zwei Druckstände.",["P1","P2"],1)));
        var result=await Pipeline(Create(Refs(A,B),client,read)).ProcessAsync(Question);
        Effects(read,client,1,1);AssertProjection(client,Question,view);
        AssertResult(result.Value,Completed(InformationNeedClarificationRequired.Complete(view,"Welche Pumpe meinst du?",
            [new("Zwei Druckstände.",StatementKind.Derived,[Whole(A),Whole(B)])])));
    }
}
