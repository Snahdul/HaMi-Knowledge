// PA05 supplementary native transport test. All requests end at an in-memory
// handler; no production endpoint, credential, provider network or database.
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HaMi.Knowledge.Contracts;
using Microsoft.Extensions.AI;
#if OPENAI
using OpenAI;
using System.ClientModel;
using System.ClientModel.Primitives;
#pragma warning disable OPENAI001
#else
using OllamaSharp;
#endif

const string question="Welche Messwerte sind dokumentiert?";
#if OPENAI
const string provider="openai";
const string model="gpt-6.2-sol";
const string baseAddress="http://127.0.0.1:19051/v1";
const string address=baseAddress+"/responses";
#else
const string provider="ollama";
const string model="granite4.2:8b";
const string baseAddress="http://127.0.0.1:19052";
const string address=baseAddress+"/api/chat";
#endif
if((args.Length!=3&&args.Length!=4)||Directory.Exists(args[1]))return 2;
#if OPENAI
if(args.Length==4&&args[3]!="completion")return 2;
#else
if(args.Length!=3)return 2;
#endif
var module=Path.GetFullPath(args[0]);
var work=Path.GetFullPath(args[1]);
using var schemas=JsonDocument.Parse(File.ReadAllBytes(args[2]));
Directory.CreateDirectory(work);
var definitions=Path.Combine(work,"definitions");Directory.CreateDirectory(definitions);
var time=new DateTimeOffset(2026,12,11,0,0,0,TimeSpan.Zero);
var sources=Enumerable.Range(1,3).Select(i=>new KnowledgeSource(new("sample-"+i,"rev-"+i,"test:"+i,"Messblatt "+i,
    time.AddDays(-i),time.AddHours(-i)),"Messwert "+i+" 🧪: "+(i*10)+".")).ToArray();
string Response(KnowledgeSource[] visible)
{
    if(visible.Length==0)return """{"Need":"Determined","Parts":[{"Assessment":"Open","Description":"Messwert","Limit":0,"Explanation":"Nicht belegt.","Context":[]}]}""";
    var id="P"+visible.Length;
    return JsonSerializer.Serialize(new{Need="Determined",Parts=new[]{new
    {
        Assessment="Fulfilled",Description="Messwert",Sources=new[]{new{PassageId=id}},
        Statements=new[]{new{Text=visible[^1].Text,Kind=0,Evidence=new[]{id}}}
    }}});
}
IChatClient Native(HttpClient http)=>
#if OPENAI
    new OpenAIClient(new ApiKeyCredential("synthetic-offline-fixture"),new OpenAIClientOptions
    {
        Endpoint=new Uri(baseAddress),Transport=new HttpClientPipelineTransport(http),RetryPolicy=new ClientRetryPolicy(0)
    }).GetResponsesClient().AsIChatClient(model);
#else
    new OllamaApiClient(http,model);
#endif
int dbSpans=0;
using var listener=new ActivityListener
{
    ShouldListenTo=s=>s.Name.StartsWith("Npgsql",StringComparison.OrdinalIgnoreCase),
    Sample=(ref ActivityCreationOptions<ActivityContext> _)=>ActivitySamplingResult.AllData,
    SampleUsingParentId=(ref ActivityCreationOptions<string> _)=>ActivitySamplingResult.AllData,
    ActivityStarted=_=>Interlocked.Increment(ref dbSpans)
};
ActivitySource.AddActivityListener(listener);
void Save(string path,object value)=>File.WriteAllText(Path.Combine(work,path+".json"),JsonSerializer.Serialize(value));
async Task Run(string label,KnowledgeSource[] admitted,bool authorized,bool control=false,bool invalid=false)
{
    var visible=admitted.Where(s=>s.Text.Length>0).ToArray();
    var scope=new KnowledgeScope([..admitted],time);
    var file=Path.Combine(work,label+"-scope.json");
    File.WriteAllText(file,JsonSerializer.Serialize(scope));
    var fixture=Response(visible);
    using var handler=new FixtureHandler(model,address,fixture);
    using var http=new HttpClient(handler){BaseAddress=new Uri(baseAddress),Timeout=TimeSpan.FromSeconds(15)};
    using var native=Native(http);
    using var client=new WireClient(native);
    int before=dbSpans;
    int exit=-1;
    string returned="";
    if(control)
    {
        // Positive transport oracle control only: never substitutes for the
        // dynamic schema supplied by the actual product in the other cases.
        var messages=new[]{new ChatMessage(ChatRole.User,question),new ChatMessage(ChatRole.User,"Synthetic fixture context.")};
        var result=await client.GetResponseAsync(messages,new ChatOptions
        {ResponseFormat=ChatResponseFormat.ForJsonSchema(schemas.RootElement[visible.Length])});
        returned=result.Text??"";
        exit=returned==fixture?0:1;
    }
    else
    {
        string[] hostArgs=["--Mode","KnowledgeQuery","--DefinitionsDirectory",definitions,"--TrustedModulePaths:0",module,
            "--ScopeFile",file,"--Input",question];
        if(authorized)hostArgs=[..hostArgs,"--AllowedCapabilities:0","knowledge"];
        var stdout=Console.Out;using var buffer=new StringWriter();
        try{Console.SetOut(buffer);exit=await KnowledgeHost.RunAsync(hostArgs,client);}
        finally{Console.SetOut(stdout);}
        returned=buffer.ToString();
    }
    File.WriteAllText(Path.Combine(work,label+"-output.txt"),returned);
    for(int i=0;i<handler.Bodies.Count;i++)
        File.WriteAllText(Path.Combine(work,label+"-wire-"+i+".json"),handler.Bodies[i]);
    Save(label+"-metrics",new
    {
        Provider=provider,Control=control,Authorized=authorized,Invalid=invalid,Exit=exit,
        client.Calls,Attempts=handler.Attempts,Sent=handler.Bodies.Count,
        DbSpans=dbSpans-before,HandlerInvalid=handler.Invalid,HasSchema=client.Schema.HasValue
    });
    Console.WriteLine(label+" exit="+exit+" calls="+client.Calls+" transport="+handler.Attempts);
}
#if OPENAI
// Independent completion oracle. It uses the actual SDK deserializer and
// the same WireClient as PA05. No Knowledge projection or gold answer here.
if(args.Length==4)
{
    var cases=new (string Name,string Expected)[]
    {
        ("completed","Stop"),("reasoning","Stop"),("explicit-stop","Stop"),
        ("missing-status","Failure"),("failed","Failure"),("incomplete","Failure"),
        ("cancelled-status","Failure"),("queued","Failure"),("in-progress","Failure"),
        ("unknown-status","Failure"),("error","Failure"),("incomplete-details","Failure"),
        ("message-missing-status","Failure"),("message-incomplete","Failure"),("user-role","Failure"),
        ("duplicate-message","Failure"),("no-message","Failure"),("reasoning-only","Failure"),
        ("function-call","Failure"),("refusal","Failure"),("mixed-content","Failure"),
        ("duplicate-text","Failure"),("empty-text","Failure"),("malformed-envelope","Failure"),
        ("extra-envelope","Failure"),("duplicate-envelope","Failure"),("nonobject-envelope","Failure"),
        ("array-envelope","Failure"),("missing-native","Failure"),("contradictory-finish","Failure"),
        ("incomplete-with-stop","Failure"),("http-error","Failure"),
        ("cancel-before","Cancelled"),("cancel-in-flight","Cancelled"),
        ("reasoning-completed","Stop"),("reasoning-incomplete","Failure"),
        ("reasoning-in-progress","Failure"),("text-mismatch","Failure")
    };
    int passed=0;
    foreach(var (name,expected) in cases)
    {
        using var cts=new CancellationTokenSource();
        var fixture=Response([sources[0]]);
        using var handler=new FixtureHandler(model,address,fixture,name,cts);
        using var http=new HttpClient(handler){BaseAddress=new Uri(baseAddress),Timeout=TimeSpan.FromSeconds(15)};
        using var native=Native(http);
        using var observed=new CompletionObservation(native,name);
        using var client=new WireClient(observed);
        if(name=="cancel-before")cts.Cancel();
        var actual="Unexpected";
        string text="",finish="",exception="";
        try
        {
            var result=await client.GetResponseAsync(
                [new ChatMessage(ChatRole.User,question),new ChatMessage(ChatRole.User,"Synthetic fixture context.")],
                new ChatOptions{ResponseFormat=ChatResponseFormat.ForJsonSchema(schemas.RootElement[1])},cts.Token);
            text=result.Text??"";finish=result.FinishReason?.ToString()??"<null>";
            if(result.FinishReason==ChatFinishReason.Stop&&text==fixture)actual="Stop";
            else if(result.FinishReason==ChatFinishReason.Length&&text.Length==0)actual="Failure";
        }
        catch(OperationCanceledException e) when(cts.IsCancellationRequested)
        {actual="Cancelled";exception=e.GetType().Name;}
        catch(ClientResultException e) when(name=="http-error"&&e.Status==400)
        {actual="Failure";exception=e.GetType().Name;}
        catch(JsonException e) when(name is "unknown-status" or "missing-status" or "message-missing-status")
        {actual="Failure";exception=e.GetType().Name;}
        catch(Exception e)
        {exception=e.GetType().FullName??e.GetType().Name;}
        var valid=actual==expected&&handler.Attempts==(name=="cancel-before"?0:1)&&!handler.Invalid&&dbSpans==0;
        if(valid)passed++;
        Save("completion-"+name,new{Expected=expected,Actual=actual,Finish=finish,Text=text,Exception=exception,
            handler.Attempts,HandlerInvalid=handler.Invalid,DbSpans=dbSpans,observed.NativeFinish,observed.NativeType,
            NativeStatus=observed.NativeStatus,NativeMessages=observed.NativeMessages});
        if(handler.ResponseBody is not null)
            File.WriteAllText(Path.Combine(work,"completion-"+name+"-response.json"),handler.ResponseBody);
        Console.WriteLine("B01-"+name+"="+(valid?"PASS":"FAIL")+" expected="+expected+" actual="+actual+
            " finish="+finish+" exception="+exception+" attempts="+handler.Attempts);
    }
    Console.WriteLine($"TOTAL={cases.Length} PASS={passed} FAIL={cases.Length-passed} DB_SPANS={dbSpans}");
    return passed==cases.Length?0:1;
}
#endif
for(int n=0;n<=3;n++)await Run("control-"+n,sources.Take(n).ToArray(),true,control:true);
await Run("empty",[],true);
await Run("empty-text",[sources[0] with{Text=""}],true);
await Run("one",[sources[0]],true);
await Run("two",[sources[0],sources[1]],true);
await Run("two-mixed",[sources[0],sources[1] with{Text=""},sources[2]],true);
await Run("three",sources,true);
await Run("denied",sources,false);
await Run("invalid",[sources[0],sources[0]],true,invalid:true);
Console.WriteLine("DB_SPANS="+dbSpans);
return dbSpans==0?0:1;

#if OPENAI
sealed class CompletionObservation(IChatClient inner,string variant):DelegatingChatClient(inner)
{
    public string NativeFinish{get;private set;}="";
    public string NativeType{get;private set;}="";
    public string NativeStatus{get;private set;}="";
    public int NativeMessages{get;private set;}
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,
        CancellationToken cancellationToken=default)
    {
        var response=await base.GetResponseAsync(messages,options,cancellationToken);
        NativeFinish=response.FinishReason?.ToString()??"<null>";
        NativeType=response.RawRepresentation?.GetType().FullName??"<null>";
        NativeStatus=(response.RawRepresentation as OpenAI.Responses.ResponseResult)?.Status?.ToString()??"<null>";
        NativeMessages=response.Messages.Count;
        if(variant=="missing-native")response.RawRepresentation=null;
        if(variant is "explicit-stop" or "incomplete-with-stop")response.FinishReason=ChatFinishReason.Stop;
        if(variant=="contradictory-finish")response.FinishReason=ChatFinishReason.Length;
        if(variant=="text-mismatch")
        {
            response.Messages[0].Contents.Clear();
            response.Messages[0].Contents.Add(new TextContent("""{"AssessmentResult":{"Unexpected":true}}"""));
        }
        return response;
    }
}
#endif

sealed class FixtureHandler(string model,string address,string fixture
#if OPENAI
    ,string variant="completed",CancellationTokenSource? cancellation=null
#endif
    ):HttpMessageHandler
{
    public int Attempts{get;private set;}
    public bool Invalid{get;private set;}
    public List<string> Bodies{get;}=[];
#if OPENAI
    public string? ResponseBody{get;private set;}
#endif
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token)
    {
        Attempts++;
        if(Attempts!=1||req.Method!=HttpMethod.Post||req.RequestUri?.AbsoluteUri!=address||req.Content is null)
        {Invalid=true;throw new InvalidOperationException("Unexpected synthetic request");}
        Bodies.Add(await req.Content.ReadAsStringAsync(token));
#if OPENAI
        if(variant=="cancel-in-flight")
        {
            cancellation!.Cancel();
            token.ThrowIfCancellationRequested();
        }
        var wrapped=JsonSerializer.Serialize(new{AssessmentResult=JsonDocument.Parse(fixture).RootElement});
        var result=JsonSerializer.Serialize(new{id="resp_fixture",@object="response",created_at=1796947200,status="completed",
            error=(object?)null,incomplete_details=(object?)null,model,store=false,
            output=new[]{new{type="message",id="msg_fixture",role="assistant",status="completed",
                content=new[]{new{type="output_text",text=wrapped,annotations=Array.Empty<object>()}}}},
            usage=new{input_tokens=1,output_tokens=1,total_tokens=2,input_tokens_details=new{cached_tokens=0},
                output_tokens_details=new{reasoning_tokens=0}}});
        var root=JsonNode.Parse(result)!.AsObject();
        var output=root["output"]!.AsArray();
        var message=output[0]!.AsObject();
        var content=message["content"]!.AsArray();
        var item=content[0]!.AsObject();
        switch(variant)
        {
            case "completed":case "explicit-stop":case "missing-native":case "contradictory-finish":case "text-mismatch":break;
            case "reasoning":
                output.Insert(0,JsonNode.Parse("""{"type":"reasoning","id":"rs_fixture","summary":[]}"""));break;
            case "reasoning-completed":case "reasoning-incomplete":case "reasoning-in-progress":
                output.Insert(0,new JsonObject
                {
                    ["type"]="reasoning",["id"]="rs_fixture",["summary"]=new JsonArray(),
                    ["status"]=variant=="reasoning-completed"?"completed":variant=="reasoning-incomplete"?"incomplete":"in_progress"
                });break;
            case "missing-status":root.Remove("status");break;
            case "failed":root["status"]="failed";break;
            case "incomplete":case "incomplete-with-stop":root["status"]="incomplete";break;
            case "cancelled-status":root["status"]="cancelled";break;
            case "queued":root["status"]="queued";break;
            case "in-progress":root["status"]="in_progress";break;
            case "unknown-status":root["status"]="unknown_fixture_status";break;
            case "error":root["error"]=JsonNode.Parse("""{"code":"server_error","message":"Synthetic error"}""");break;
            case "incomplete-details":root["incomplete_details"]=JsonNode.Parse("""{"reason":"max_output_tokens"}""");break;
            case "message-missing-status":message.Remove("status");break;
            case "message-incomplete":message["status"]="incomplete";break;
            case "user-role":message["role"]="user";break;
            case "duplicate-message":
                var duplicate=message.DeepClone();duplicate["id"]="msg_other";output.Add(duplicate);break;
            case "no-message":output.Clear();break;
            case "reasoning-only":
                output.Clear();output.Add(JsonNode.Parse("""{"type":"reasoning","id":"rs_fixture","summary":[]}"""));break;
            case "function-call":
                output.Add(JsonNode.Parse("""{"type":"function_call","id":"fc_fixture","call_id":"call_fixture","name":"forbidden_tool","arguments":"{}","status":"completed"}"""));break;
            case "refusal":
                content.Clear();content.Add(JsonNode.Parse("""{"type":"refusal","refusal":"Synthetic refusal"}"""));break;
            case "mixed-content":content.Add(JsonNode.Parse("""{"type":"refusal","refusal":"Synthetic refusal"}"""));break;
            case "duplicate-text":content.Add(item.DeepClone());break;
            case "empty-text":item["text"]="";break;
            case "malformed-envelope":item["text"]="{";break;
            case "extra-envelope":item["text"]=wrapped[..^1]+",\"extra\":true}";break;
            case "duplicate-envelope":item["text"]=wrapped[..^1]+",\"AssessmentResult\":{}}";break;
            case "nonobject-envelope":item["text"]="""{"AssessmentResult":null}""";break;
            case "array-envelope":item["text"]="[]";break;
            case "http-error":
                ResponseBody="""{"error":{"code":"invalid_request_error","message":"Synthetic HTTP error","type":"invalid_request_error"}}""";
                return new(HttpStatusCode.BadRequest){Content=new StringContent(ResponseBody,Encoding.UTF8,"application/json")};
            default:throw new InvalidOperationException("Unknown synthetic fixture variant");
        }
        result=root.ToJsonString();
        ResponseBody=result;
#else
        var result=JsonSerializer.Serialize(new{model,created_at="2026-12-11T00:00:00Z",
            message=new{role="assistant",content=fixture},done=true,done_reason="stop",
            total_duration=1000,load_duration=100,prompt_eval_count=1,eval_count=1});
#endif
        return new(HttpStatusCode.OK){Content=new StringContent(result,Encoding.UTF8,"application/json")};
    }
}

sealed class WireClient(IChatClient inner):DelegatingChatClient(inner)
{
    public int Calls{get;private set;}
    public JsonElement? Schema{get;private set;}
#if OPENAI
    private static ChatResponse Failed() =>
        new(new ChatMessage(ChatRole.Assistant,"")){FinishReason=ChatFinishReason.Length};

    // Pure provider syntax adaptation, only for the actual supplied schema.
    // No answer assessment, evidence mapping or new domain classification.
    private static JsonElement Envelope(JsonElement schema)
    {
        JsonNode Adapt(JsonNode node)
        {
            if(node is JsonArray a)return new JsonArray(a.Select(x=>x is null?null:Adapt(x)).ToArray());
            if(node is not JsonObject o)return node.DeepClone();
            var b=new JsonObject();
            foreach(var (key,value) in o)
            {
                if(key=="oneOf")b["anyOf"]=Adapt(value!);
                else if(key=="const")b["enum"]=new JsonArray(value!.DeepClone());
                else if(key=="minLength"&&value!.GetValue<int>()==1)b["pattern"]="[\\s\\S]+";
                else b[key]=value is null?null:Adapt(value);
            }
            return b;
        }
        return JsonSerializer.SerializeToElement(new JsonObject{["type"]="object",
            ["properties"]=new JsonObject{["AssessmentResult"]=Adapt(JsonNode.Parse(schema.GetRawText())!)},
            ["required"]=new JsonArray(JsonValue.Create("AssessmentResult")),["additionalProperties"]=false});
    }
#endif
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,CancellationToken cancellationToken=default)
    {
        Calls++;Schema=(options?.ResponseFormat as ChatResponseFormatJson)?.Schema;
#if OPENAI
        var configured=options?.Clone()??new ChatOptions();
        configured.ResponseFormat=null;
        configured.RawRepresentationFactory=_=>new OpenAI.Responses.CreateResponseOptions
        {
            StoredOutputEnabled=false,
            TextOptions=Schema is { } s?new(){TextFormat=OpenAI.Responses.ResponseTextFormat.CreateJsonSchemaFormat(
                "knowledge_assessment",BinaryData.FromString(Envelope(s).GetRawText()),null,true)}:null
        };
        cancellationToken.ThrowIfCancellationRequested();
        ChatResponse response;
        try
        {
            response=await base.GetResponseAsync(messages,configured,cancellationToken);
        }
        catch(JsonException)
        {
            // Invalid native JSON, not an ordinary domain outcome.
            cancellationToken.ThrowIfCancellationRequested();
            return Failed();
        }
        catch(ArgumentOutOfRangeException)
        {
            // This locked SDK rejects unknown native status enum values here.
            // Treat a rejected provider representation as technical failure.
            cancellationToken.ThrowIfCancellationRequested();
            return Failed();
        }
        cancellationToken.ThrowIfCancellationRequested();

        // Responses reports completion in the typed provider result; absence
        // of a MEAI finish reason alone establishes neither success nor failure.
        if(response.RawRepresentation is not OpenAI.Responses.ResponseResult native||
            native.Status!=OpenAI.Responses.ResponseStatus.Completed||
            native.Error is not null||native.IncompleteStatusDetails is not null||
            response.FinishReason is { } finish&&finish!=ChatFinishReason.Stop)
            return Failed();

        var assistant=native.OutputItems.OfType<OpenAI.Responses.MessageResponseItem>().ToArray();
        if(native.OutputItems.Any(item=>item is not (OpenAI.Responses.MessageResponseItem or OpenAI.Responses.ReasoningResponseItem))||
            native.OutputItems.OfType<OpenAI.Responses.ReasoningResponseItem>()
                .Any(item=>item.Status is { } status&&status!=OpenAI.Responses.ReasoningStatus.Completed)||
            assistant.Length!=1||
            assistant[0].Role!=OpenAI.Responses.MessageRole.Assistant||
            assistant[0].Status!=OpenAI.Responses.MessageStatus.Completed||
            assistant[0].Content.Count!=1||
            assistant[0].Content[0].Kind!=OpenAI.Responses.ResponseContentPartKind.OutputText||
            string.IsNullOrWhiteSpace(assistant[0].Content[0].Text)||
            response.Messages.Count!=1||response.Messages[0].Role!=ChatRole.Assistant||
            response.Messages.SelectMany(message=>message.Contents).Any(content=>content is FunctionCallContent)||
            !string.Equals(response.Text,assistant[0].Content[0].Text,StringComparison.Ordinal))
            return Failed();

        // Strip only the provider envelope after verified completion.
        // Knowledge owns the validity and semantics of the enclosed assessment.
        try
        {
            using var doc=JsonDocument.Parse(assistant[0].Content[0].Text);
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||root.EnumerateObject().Count()!=1||
                !root.TryGetProperty("AssessmentResult",out var value)||value.ValueKind!=JsonValueKind.Object)
                return Failed();
            cancellationToken.ThrowIfCancellationRequested();
            return new(new ChatMessage(ChatRole.Assistant,value.GetRawText()))
                {FinishReason=ChatFinishReason.Stop,Usage=response.Usage};
        }
        catch(JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Failed();
        }
#else
        return await base.GetResponseAsync(messages,options,cancellationToken);
#endif
    }
}
