using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Knowledge.Tests;

/// <summary>Checks the explicit, bounded V6 schema grammar. No production code is used.</summary>
internal static class SchemaOracle
{
    private static JsonElement[] Alternatives(JsonElement schema)
    {
        var one=schema.TryGetProperty("oneOf",out var a);
        var any=schema.TryGetProperty("anyOf",out var b);
        Assert.IsTrue(one!=any,"Exactly one alternative combinator");
        Assert.IsFalse(schema.TryGetProperty("properties",out _),"No sibling properties on union");
        return (one?a:b).EnumerateArray().ToArray();
    }
    private static string Tag(JsonElement schema)
    {
        if(schema.TryGetProperty("const",out var tag))return tag.GetString()!;
        return schema.GetProperty("enum").EnumerateArray().Single().GetString()!;
    }
    private static JsonElement Object(JsonElement schema,params string[] fields)
    {
        Assert.AreEqual("object",schema.GetProperty("type").GetString());
        Assert.IsFalse(schema.GetProperty("additionalProperties").GetBoolean());
        var properties=schema.GetProperty("properties");
        CollectionAssert.AreEquivalent(fields,properties.EnumerateObject().Select(x=>x.Name).ToArray());
        CollectionAssert.AreEquivalent(fields,schema.GetProperty("required").EnumerateArray().Select(x=>x.GetString()).ToArray());
        return properties;
    }
    private static void String(JsonElement schema)
    {
        Assert.AreEqual("string",schema.GetProperty("type").GetString());
        Assert.IsTrue(schema.TryGetProperty("minLength",out var m)&&m.GetInt32()==1||
            schema.TryGetProperty("pattern",out var p)&&p.GetString()=="[\\s\\S]+");
    }
    private static JsonElement Array(JsonElement schema,int min=0,int? max=null)
    {
        Assert.AreEqual("array",schema.GetProperty("type").GetString());
        Assert.AreEqual(min,schema.TryGetProperty("minItems",out var m)?m.GetInt32():0);
        if(max.HasValue)Assert.AreEqual(max.Value,schema.GetProperty("maxItems").GetInt32());
        else Assert.IsFalse(schema.TryGetProperty("maxItems",out _),"Unexpected cap");
        return schema.GetProperty("items");
    }
    private static void Id(JsonElement schema,int count)
    {
        Assert.AreEqual("string",schema.GetProperty("type").GetString());
        CollectionAssert.AreEquivalent(Enumerable.Range(1,count).Select(i=>"P"+i).ToArray(),
            schema.GetProperty("enum").EnumerateArray().Select(x=>x.GetString()).ToArray());
    }
    private static void EnumValues(JsonElement schema,params int[] expected)
    {
        Assert.AreEqual("integer",schema.GetProperty("type").GetString());
        CollectionAssert.AreEquivalent(expected,schema.GetProperty("enum").EnumerateArray().Select(x=>x.GetInt32()).ToArray());
    }
    private static void Statements(JsonElement schema,int count,int min=0)
    {
        var item=Array(schema,min,count==0?0:null);
        if(count==0)return;
        var p=Object(item,"Text","Kind","Evidence");
        String(p.GetProperty("Text"));EnumValues(p.GetProperty("Kind"),0,1);
        Id(Array(p.GetProperty("Evidence"),1),count);
    }
    private static void CheckEnums(JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.Object)
        {
            foreach(var p in value.EnumerateObject())
            {
                if(p.Name=="enum")Assert.IsTrue(p.Value.GetArrayLength()>0,"Empty enum is invalid JSON Schema.");
                CheckEnums(p.Value);
            }
        }
        else if(value.ValueKind==JsonValueKind.Array)
            foreach(var item in value.EnumerateArray())CheckEnums(item);
    }
    internal static void Check(JsonElement schema,int count)
    {
        Assert.AreEqual("object",schema.GetProperty("type").GetString());
        CheckEnums(schema);
        var cases=Alternatives(schema);
        Assert.AreEqual(2,cases.Length);
        var determined=cases.Single(x=>Tag(x.GetProperty("properties").GetProperty("Need"))=="Determined");
        var clarification=cases.Single(x=>Tag(x.GetProperty("properties").GetProperty("Need"))=="ClarificationRequired");
        var cp=Object(clarification,"Need","Question","Context");
        String(cp.GetProperty("Question"));Statements(cp.GetProperty("Context"),count);
        var dp=Object(determined,"Need","Parts");
        var partSchema=Array(dp.GetProperty("Parts"),1);
        var parts=partSchema.TryGetProperty("oneOf",out _)||partSchema.TryGetProperty("anyOf",out _)?Alternatives(partSchema):new[]{partSchema};
        Assert.AreEqual(count==0?1:3,parts.Length);
        var open=Object(parts.Single(x=>Tag(x.GetProperty("properties").GetProperty("Assessment"))=="Open"),
            "Assessment","Description","Limit","Explanation","Context");
        String(open.GetProperty("Description"));String(open.GetProperty("Explanation"));
        EnumValues(open.GetProperty("Limit"),0,1,2);Statements(open.GetProperty("Context"),count);
        if(count==0)return;
        var filled=parts.Where(x=>Tag(x.GetProperty("properties").GetProperty("Assessment"))=="Fulfilled").ToArray();
        Assert.AreEqual(2,filled.Length);
        foreach(var branch in filled)
        {
            var p=Object(branch,"Assessment","Description","Sources","Statements");
            String(p.GetProperty("Description"));
            var sources=p.GetProperty("Sources");
            var nonempty=sources.TryGetProperty("minItems",out var min)&&min.GetInt32()==1;
            var match=Object(Array(sources,nonempty?1:0,nonempty?null:0),"PassageId");
            Id(match.GetProperty("PassageId"),count);
            Statements(p.GetProperty("Statements"),count,nonempty?0:1);
        }
        Assert.AreEqual(1,filled.Count(x=>x.GetProperty("properties").GetProperty("Sources").TryGetProperty("maxItems",out _)));
    }
}


// Independent controls for the checker itself, including the zero-passage edge case.
[TestClass]
public sealed class PassageSchemaOracleControls
{
    private static readonly string[] ReferenceSchemas =
    [
        """{"type":"object","oneOf":[{"type":"object","properties":{"Need":{"type":"string","const":"Determined"},"Parts":{"type":"array","items":{"type":"object","properties":{"Assessment":{"type":"string","const":"Open"},"Description":{"type":"string","minLength":1},"Limit":{"type":"integer","enum":[0,1,2]},"Explanation":{"type":"string","minLength":1},"Context":{"type":"array","items":{"type":"object","properties":{},"required":[],"additionalProperties":false},"minItems":0,"maxItems":0}},"required":["Assessment","Description","Limit","Explanation","Context"],"additionalProperties":false},"minItems":1}},"required":["Need","Parts"],"additionalProperties":false},{"type":"object","properties":{"Need":{"type":"string","const":"ClarificationRequired"},"Question":{"type":"string","minLength":1},"Context":{"type":"array","items":{"type":"object","properties":{},"required":[],"additionalProperties":false},"minItems":0,"maxItems":0}},"required":["Need","Question","Context"],"additionalProperties":false}]}""",
        """{"type":"object","oneOf":[{"type":"object","properties":{"Need":{"type":"string","const":"Determined"},"Parts":{"type":"array","items":{"oneOf":[{"type":"object","properties":{"Assessment":{"type":"string","const":"Fulfilled"},"Description":{"type":"string","minLength":1},"Sources":{"type":"array","items":{"type":"object","properties":{"PassageId":{"type":"string","enum":["P1"]}},"required":["PassageId"],"additionalProperties":false},"minItems":1},"Statements":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":0}},"required":["Assessment","Description","Sources","Statements"],"additionalProperties":false},{"type":"object","properties":{"Assessment":{"type":"string","const":"Fulfilled"},"Description":{"type":"string","minLength":1},"Sources":{"type":"array","items":{"type":"object","properties":{"PassageId":{"type":"string","enum":["P1"]}},"required":["PassageId"],"additionalProperties":false},"minItems":0,"maxItems":0},"Statements":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":1}},"required":["Assessment","Description","Sources","Statements"],"additionalProperties":false},{"type":"object","properties":{"Assessment":{"type":"string","const":"Open"},"Description":{"type":"string","minLength":1},"Limit":{"type":"integer","enum":[0,1,2]},"Explanation":{"type":"string","minLength":1},"Context":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":0}},"required":["Assessment","Description","Limit","Explanation","Context"],"additionalProperties":false}]},"minItems":1}},"required":["Need","Parts"],"additionalProperties":false},{"type":"object","properties":{"Need":{"type":"string","const":"ClarificationRequired"},"Question":{"type":"string","minLength":1},"Context":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":0}},"required":["Need","Question","Context"],"additionalProperties":false}]}""",
        """{"type":"object","oneOf":[{"type":"object","properties":{"Need":{"type":"string","const":"Determined"},"Parts":{"type":"array","items":{"oneOf":[{"type":"object","properties":{"Assessment":{"type":"string","const":"Fulfilled"},"Description":{"type":"string","minLength":1},"Sources":{"type":"array","items":{"type":"object","properties":{"PassageId":{"type":"string","enum":["P1","P2"]}},"required":["PassageId"],"additionalProperties":false},"minItems":1},"Statements":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1","P2"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":0}},"required":["Assessment","Description","Sources","Statements"],"additionalProperties":false},{"type":"object","properties":{"Assessment":{"type":"string","const":"Fulfilled"},"Description":{"type":"string","minLength":1},"Sources":{"type":"array","items":{"type":"object","properties":{"PassageId":{"type":"string","enum":["P1","P2"]}},"required":["PassageId"],"additionalProperties":false},"minItems":0,"maxItems":0},"Statements":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1","P2"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":1}},"required":["Assessment","Description","Sources","Statements"],"additionalProperties":false},{"type":"object","properties":{"Assessment":{"type":"string","const":"Open"},"Description":{"type":"string","minLength":1},"Limit":{"type":"integer","enum":[0,1,2]},"Explanation":{"type":"string","minLength":1},"Context":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1","P2"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":0}},"required":["Assessment","Description","Limit","Explanation","Context"],"additionalProperties":false}]},"minItems":1}},"required":["Need","Parts"],"additionalProperties":false},{"type":"object","properties":{"Need":{"type":"string","const":"ClarificationRequired"},"Question":{"type":"string","minLength":1},"Context":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1","P2"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":0}},"required":["Need","Question","Context"],"additionalProperties":false}]}""",
        """{"type":"object","oneOf":[{"type":"object","properties":{"Need":{"type":"string","const":"Determined"},"Parts":{"type":"array","items":{"oneOf":[{"type":"object","properties":{"Assessment":{"type":"string","const":"Fulfilled"},"Description":{"type":"string","minLength":1},"Sources":{"type":"array","items":{"type":"object","properties":{"PassageId":{"type":"string","enum":["P1","P2","P3"]}},"required":["PassageId"],"additionalProperties":false},"minItems":1},"Statements":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1","P2","P3"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":0}},"required":["Assessment","Description","Sources","Statements"],"additionalProperties":false},{"type":"object","properties":{"Assessment":{"type":"string","const":"Fulfilled"},"Description":{"type":"string","minLength":1},"Sources":{"type":"array","items":{"type":"object","properties":{"PassageId":{"type":"string","enum":["P1","P2","P3"]}},"required":["PassageId"],"additionalProperties":false},"minItems":0,"maxItems":0},"Statements":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1","P2","P3"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":1}},"required":["Assessment","Description","Sources","Statements"],"additionalProperties":false},{"type":"object","properties":{"Assessment":{"type":"string","const":"Open"},"Description":{"type":"string","minLength":1},"Limit":{"type":"integer","enum":[0,1,2]},"Explanation":{"type":"string","minLength":1},"Context":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1","P2","P3"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":0}},"required":["Assessment","Description","Limit","Explanation","Context"],"additionalProperties":false}]},"minItems":1}},"required":["Need","Parts"],"additionalProperties":false},{"type":"object","properties":{"Need":{"type":"string","const":"ClarificationRequired"},"Question":{"type":"string","minLength":1},"Context":{"type":"array","items":{"type":"object","properties":{"Text":{"type":"string","minLength":1},"Kind":{"type":"integer","enum":[0,1]},"Evidence":{"type":"array","items":{"type":"string","enum":["P1","P2","P3"]},"minItems":1}},"required":["Text","Kind","Evidence"],"additionalProperties":false},"minItems":0}},"required":["Need","Question","Context"],"additionalProperties":false}]}""",
    ];

    [TestMethod,DataRow(0),DataRow(1),DataRow(2),DataRow(3)]
    public void ReferenceShapeAccepted(int count)
    {
        using var doc=JsonDocument.Parse(ReferenceSchemas[count]);
        SchemaOracle.Check(doc.RootElement,count);
    }

    [TestMethod,DataRow("extra-field"),DataRow("missing-bound"),DataRow("unknown-id"),
        DataRow("empty-enum"),DataRow("zero-scope-evidence"),DataRow("global-case")]
    public void IncorrectShapeRejected(string mutation)
    {
        var node=System.Text.Json.Nodes.JsonNode.Parse(ReferenceSchemas[mutation=="zero-scope-evidence"?0:1])!.AsObject();
        var branches=node["oneOf"]!.AsArray();
        var parts=branches[0]!["properties"]!["Parts"]!;
        switch(mutation)
        {
            case "extra-field": branches[0]!["additionalProperties"]=true;break;
            case "missing-bound": parts.AsObject().Remove("minItems");break;
            case "unknown-id": parts["items"]!["oneOf"]![0]!["properties"]!["Sources"]!["items"]!["properties"]!["PassageId"]!["enum"]![0]="P2";break;
            case "empty-enum": parts["items"]!["oneOf"]![0]!["properties"]!["Sources"]!["items"]!["properties"]!["PassageId"]!["enum"]=new System.Text.Json.Nodes.JsonArray();break;
            case "zero-scope-evidence": parts["items"]!["properties"]!["Context"]!.AsObject().Remove("maxItems");break;
            case "global-case": branches[0]!["properties"]!["Case"]=new System.Text.Json.Nodes.JsonObject{["type"]="string"};break;
            default: throw new AssertFailedException("Unknown test mutation");
        }
        using var doc=JsonDocument.Parse(node.ToJsonString());
        bool rejected=false;
        try{SchemaOracle.Check(doc.RootElement,mutation=="zero-scope-evidence"?0:1);}
        catch(Exception e) when(e is AssertFailedException or KeyNotFoundException or InvalidOperationException){rejected=true;}
        Assert.IsTrue(rejected,"Incorrect schema accepted: "+mutation);
    }
}
