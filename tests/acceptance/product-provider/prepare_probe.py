"""Generate an additive product-bound probe from the frozen PA05/B01 fixture.
Original source, case set, wire schema and Python oracle remain unchanged.
The observer does not perform adaptation, validation, or JSON unwrapping.
"""
from pathlib import Path
import hashlib

here = Path(__file__).resolve().parent
original = here.parent / "PassageWireProbe.cs"
raw = original.read_bytes()
assert hashlib.sha256(raw).hexdigest() == "4ed3f8e0b0c18c5b792faae2d82891adf57dcafbd89fc2f4b098ae3d7056ff09"
s = raw.decode("utf-8")

def replace(a,b):
    global s
    assert s.count(a) == 1, (a, s.count(a))
    s = s.replace(a,b)

replace('const string question=', '''if (!ProductProviderApi.Available)
{
    Console.WriteLine("P00-PRODUCT-PROVIDER-FACTORY=RED");
    Console.WriteLine("BEHAVIOR=NOT_RUN_API_MISSING");
    return 3;
}
Console.WriteLine("P00-PRODUCT-PROVIDER-FACTORY=PASS");

const string question=''')
replace('ChatResponseFormat.ForJsonSchema(schemas.RootElement[visible.Length])','ChatResponseFormat.ForJsonSchema(schemas.RootElement[visible.Length],"knowledge_assessment")')
replace('ChatResponseFormat.ForJsonSchema(schemas.RootElement[1])','ChatResponseFormat.ForJsonSchema(schemas.RootElement[1],"knowledge_assessment")')
replace('HasSchema=client.Schema.HasValue','HasSchema=client.Schema.HasValue&&client.SchemaNamed')
replace('else if(result.FinishReason==ChatFinishReason.Length&&text.Length==0)actual="Failure";',
        'else if(result.FinishReason!=ChatFinishReason.Stop&&text.Length==0)actual="Failure";')
replace('catch(JsonException e) when(name is "unknown-status" or "missing-status" or "message-missing-status")',
        'catch(ArgumentOutOfRangeException e) when(name=="unknown-status") {actual="Failure";exception=e.GetType().Name;}\n        catch(JsonException e) when(name is "unknown-status" or "missing-status" or "message-missing-status")')
replace('var valid=actual==expected&&handler.Attempts==',
        'var valid=actual==expected&&client.SchemaNamed&&handler.Attempts==')
replace('if(valid)passed++;', """// These cases cannot establish a token-limit finish. Do not copy
        // the historical test adapter's synthetic Length classification.
        if(name is "missing-native" or "malformed-envelope" or "extra-envelope" or "duplicate-envelope" or
            "nonobject-envelope" or "array-envelope" or "text-mismatch" or "user-role")
            valid &= finish!="length";
        if(valid)passed++;""")
# Retain the native test transport, all fixtures and the full independent
# domain/wire oracle. Remove only the test's own adaptation implementation.
marker='sealed class WireClient(IChatClient inner):DelegatingChatClient(inner)'
assert s.count(marker)==1
s=s.split(marker)[0]+'''sealed class WireClient(IChatClient inner):DelegatingChatClient(ProductProviderApi.Adapt(inner))
{
    public int Calls {get;private set;}
    public JsonElement? Schema {get;private set;}
    public bool SchemaNamed {get;private set;}
    public override Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages,ChatOptions? options=null,CancellationToken cancellationToken=default)
    {
        Calls++;
        var format=options?.ResponseFormat as ChatResponseFormatJson;
        Schema=format?.Schema;
        SchemaNamed=format?.SchemaName=="knowledge_assessment";
        return base.GetResponseAsync(messages,options,cancellationToken);
    }
}
sealed class OwnershipObservation(IChatClient inner):DelegatingChatClient(inner)
{
    public int Disposals {get;private set;}
    protected override void Dispose(bool disposing)
    {
        if(disposing) Disposals++;
        // Observer is deliberately non-owning. The test owns native.
    }
}
static class ProductProviderApi
{
    private static readonly Type? ProviderType=typeof(KnowledgeHost).Assembly.GetType("KnowledgeProviderIntegration");
    private static readonly System.Reflection.MethodInfo? Factory=ProviderType?.GetMethod("AdaptOpenAI",
            System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static,[typeof(IChatClient)]);
    public static bool Available=>ProviderType is { IsPublic: true }&&Factory?.ReturnType==typeof(IChatClient);
    public static IChatClient Adapt(IChatClient client)=>(IChatClient)Factory!.Invoke(null,[client])!;
}
'''
# The direct completion fixture is intentionally separate from an actual host
# request; verify the generic schema has not been accidentally re-enveloped.
replace('if(args.Length==4&&args[3]!="completion")return 2;',
        'if(args.Length==4&&args[3] is not ("completion" or "generic"))return 2;')
replace('var wrapped=JsonSerializer.Serialize(new{AssessmentResult=JsonDocument.Parse(fixture).RootElement});',
        'var wrapped=variant=="generic"?fixture:JsonSerializer.Serialize(new{AssessmentResult=JsonDocument.Parse(fixture).RootElement});')
replace('case "completed":case "explicit-stop":', 'case "generic":case "completed":case "explicit-stop":')
replace('if(args.Length==4)\n{\n    var cases=', '''if(args.Length==4&&args[3]=="generic")
{
    const string genericAnswer="""{"recognized":true,"goal":"Wissensabfrage"}""";
    using var handler=new FixtureHandler(model,address,genericAnswer,"generic");
    using var http=new HttpClient(handler){BaseAddress=new Uri(baseAddress),Timeout=TimeSpan.FromSeconds(15)};
    using var native=Native(http);
    using var ownership=new OwnershipObservation(native);
    var client=ProductProviderApi.Adapt(ownership);
    using var genericSchema=JsonDocument.Parse("""{"type":"object","properties":{"recognized":{"type":"boolean"},"goal":{"type":"string"}},"required":["recognized","goal"],"additionalProperties":false}""");
    ChatResponse response;
    try
    {
        response=await client.GetResponseAsync([new ChatMessage(ChatRole.User,question)],
            new ChatOptions{ResponseFormat=ChatResponseFormat.ForJsonSchema(genericSchema.RootElement,"intent_fixture")});
    }
    finally { client.Dispose(); }
    bool valid=response.FinishReason==ChatFinishReason.Stop&&response.Text==genericAnswer&&handler.Attempts==1&&!handler.Invalid&&dbSpans==0;
    if(handler.Bodies.Count==1)
    {
        using var wire=JsonDocument.Parse(handler.Bodies[0]);
        var root=wire.RootElement;
        var schema=root.GetProperty("text").GetProperty("format").GetProperty("schema");
        valid &= schema.GetProperty("properties").TryGetProperty("recognized",out _) &&
            !schema.GetProperty("properties").TryGetProperty("AssessmentResult",out _) &&
            root.TryGetProperty("store",out var store)&&store.ValueKind==JsonValueKind.False &&
            (!root.TryGetProperty("tools",out var tools)||tools.GetArrayLength()==0);
        File.WriteAllText(Path.Combine(work,"generic-wire.json"),handler.Bodies[0]);
    }
    else valid=false;
    Console.WriteLine("P01-GENERIC-SCHEMA-PASSTHROUGH="+(valid?"PASS":"FAIL"));
    bool nonOwning=ownership.Disposals==0;
    Console.WriteLine("P02-CALLER-OWNED-NATIVE-CLIENT="+(nonOwning?"PASS":"FAIL"));
    return valid&&nonOwning?0:1;
}
if(args.Length==4)
{
    var cases=''')
out=here/"obj"/"GeneratedProviderProbe.cs"
out.parent.mkdir(exist_ok=True)
out.write_text(s,encoding="utf-8")
print(hashlib.sha256(out.read_bytes()).hexdigest(),out)
