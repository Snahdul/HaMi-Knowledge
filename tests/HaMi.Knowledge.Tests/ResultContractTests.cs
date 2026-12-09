using System.Collections.Immutable;
using HaMi.Agentic;
using HaMi.Knowledge.Contracts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HaMi.Knowledge.Tests;

[TestClass]
public sealed class ResultContractTests
{
    private static readonly DateTimeOffset ReferenceTime = new(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
    private static readonly SourceReference Source = new("source-a", "v1", "fixture:source-a", "Inventory A");
    private static readonly KnowledgeSource Document = new(Source, "Node Lumen has port 7401.\n");
    private static readonly KnowledgeScope Scope = new([Document], ReferenceTime);
    private static readonly PassageReference Passage = new(Source.SourceId, Source.Revision, 0, Document.Text.Length);
    private static readonly GroundedStatement Statement = new("Node Lumen has port 7401.", StatementKind.Direct, [Passage]);
    private static readonly FulfilledNeedPart Fulfilled = new("Port of Lumen", [], [Statement]);
    private static readonly OpenNeedPart Open = new("Current runtime state", KnowledgeLimit.InsufficientCurrency, "No current observation is supplied.", []);

    [TestMethod, Description("T01: grounded answer retains the exact required part and source evidence.")]
    public void FulfilledWithGroundedStatement()
    {
        var result = Complete<InformationNeedFulfilled>(InformationNeedFulfilled.Complete(Scope, [Fulfilled]));
        Assert.AreEqual(Fulfilled, result.FulfilledParts.Single());
    }

    [TestMethod, Description("T01/AT05: a source find alone can fulfill a known-item request.")]
    public void FulfilledWithSourceMatch()
    {
        var part = new FulfilledNeedPart("Find the Lumen inventory", [new SourceMatch(Source, [Passage])], []);
        var result = Complete<InformationNeedFulfilled>(InformationNeedFulfilled.Complete(Scope, [part]));
        Assert.AreEqual(part, result.FulfilledParts.Single());
    }

    [TestMethod, Description("T01/AT12: partial fulfillment preserves both nonempty partitions.")]
    public void PartiallyFulfilledWithBothPartitions()
    {
        var result = Complete<InformationNeedPartiallyFulfilled>(InformationNeedPartiallyFulfilled.Complete(Scope, [Fulfilled], [Open]));
        Assert.AreEqual(Fulfilled, result.FulfilledParts.Single());
        Assert.AreEqual(Open, result.OpenParts.Single());
    }

    [TestMethod, Description("T01/AT06: empty valid scope may complete technically with domain nonfulfillment.")]
    public void NotFulfilledWithEmptyScope()
    {
        var part = new OpenNeedPart("Port of Lumen", KnowledgeLimit.InsufficientEvidence, "No source is supplied.", []);
        var result = Complete<InformationNeedNotFulfilled>(InformationNeedNotFulfilled.Complete(new([], ReferenceTime), [part]));
        Assert.AreEqual(part, result.OpenParts.Single());
    }

    [TestMethod, Description("T01/AT09: conflicting source statements remain context, not fulfilled parts.")]
    public void NotFulfilledWithConflictContext()
    {
        var other = Document with { Reference = Source with { SourceId = "source-b" }, Text = "Node Lumen has port 7402.\n" };
        var conflicting = new GroundedStatement("Node Lumen has port 7402.", StatementKind.Direct, [new("source-b", "v1", 0, other.Text.Length)]);
        var part = new OpenNeedPart("Port of Lumen", KnowledgeLimit.ConflictingEvidence, "The supplied documents disagree.", [Statement, conflicting]);
        var result = Complete<InformationNeedNotFulfilled>(InformationNeedNotFulfilled.Complete(new([Document, other], ReferenceTime), [part]));
        Assert.AreEqual(part, result.OpenParts.Single());
    }

    [TestMethod, Description("T01/AT13: concrete clarification preserves context without asserting fulfillment.")]
    public void ClarificationWithContext()
    {
        const string question = "Which node do you mean?";
        var result = Complete<InformationNeedClarificationRequired>(InformationNeedClarificationRequired.Complete(Scope, question, [Statement]));
        Assert.AreEqual(question, result.Question);
        Assert.AreEqual(Statement, result.Context.Single());
    }

    [TestMethod, Description("T01: multiple revisions of one source remain admissible and exactly referenced.")]
    public void TwoRevisionsOfOneSourceAreAdmitted()
    {
        var updated = Document with { Reference = Source with { Revision = "v2" }, Text = "Node Lumen has port 7402.\n" };
        var claim = Statement with { Text = "Node Lumen has port 7402.", Evidence = [new("source-a", "v2", 0, updated.Text.Length)] };
        var part = Fulfilled with { Statements = [claim] };
        var result = Complete<InformationNeedFulfilled>(InformationNeedFulfilled.Complete(new([Document, updated], ReferenceTime), [part]));
        Assert.AreEqual(claim, result.FulfilledParts.Single().Statements.Single());
    }

    [TestMethod, Description("T01: exact final UTF-16 code unit range resolves without off-by-one rejection.")]
    public void LastCodeUnitIsInRange()
    {
        var part = Fulfilled with { Statements = [Statement with { Evidence = [Passage with { Start = Document.Text.Length - 1, Length = 1 }] }] };
        Complete<InformationNeedFulfilled>(InformationNeedFulfilled.Complete(Scope, [part]));
        // Structural range check only; not a claim that the newline supports the statement.
    }

    [TestMethod, Description("T01: all four native union alternatives have explicit handling.")]
    public void UnionAlternativesAreExhaustive()
    {
        Assert.AreEqual("fulfilled", Label(Completed(InformationNeedFulfilled.Complete(Scope, [Fulfilled]))));
        Assert.AreEqual("partial", Label(Completed(InformationNeedPartiallyFulfilled.Complete(Scope, [Fulfilled], [Open]))));
        Assert.AreEqual("open", Label(Completed(InformationNeedNotFulfilled.Complete(Scope, [Open]))));
        Assert.AreEqual("clarification", Label(Completed(InformationNeedClarificationRequired.Complete(Scope, "Which node?", []))));
    }

    [TestMethod, Description("T01/RC.3: an uninitialized native union is never a primary output.")]
    public void DefaultUnionFailsAtFoundationBoundary() => Failed(ExecutionCompleted<KnowledgeResult>.Create(default));

    [TestMethod, Description("T01: default and empty required partitions are rejected.")]
    public void RequiredPartitionsMustBeNonempty()
    {
        Failed(InformationNeedFulfilled.Complete(Scope, []));
        Failed(InformationNeedFulfilled.Complete(Scope, default));
        Failed(InformationNeedNotFulfilled.Complete(Scope, []));
        Failed(InformationNeedNotFulfilled.Complete(Scope, default));
        Failed(InformationNeedPartiallyFulfilled.Complete(Scope, [], [Open]));
        Failed(InformationNeedPartiallyFulfilled.Complete(Scope, [Fulfilled], []));
        Failed(InformationNeedPartiallyFulfilled.Complete(Scope, default, [Open]));
        Failed(InformationNeedPartiallyFulfilled.Complete(Scope, [Fulfilled], default));
    }

    [TestMethod, Description("T01: raw data shapes are validated, including default nested collections.")]
    public void InvalidNestedPayloadFails()
    {
        Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled with { Sources = [], Statements = [] }]));
        Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled with { Sources = default }]));
        Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled with { Description = " " }]));
        Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled with { Statements = [Statement with { Text = " " }] }]));
        Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled with { Statements = [Statement with { Evidence = [] }] }]));
        Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled with { Statements = [Statement with { Evidence = default }] }]));
        Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled with { Statements = [Statement with { Kind = (StatementKind)99 }] }]));
        Failed(InformationNeedFulfilled.Complete(Scope, [null!]));
        Failed(InformationNeedNotFulfilled.Complete(Scope, [Open with { Context = default }]));
        Failed(InformationNeedNotFulfilled.Complete(Scope, [Open with { Description = " " }]));
        Failed(InformationNeedNotFulfilled.Complete(Scope, [Open with { Limit = (KnowledgeLimit)99 }]));
        Failed(InformationNeedNotFulfilled.Complete(Scope, [Open with { Explanation = " " }]));
        Failed(InformationNeedClarificationRequired.Complete(Scope, " ", []));
        Failed(InformationNeedClarificationRequired.Complete(Scope, "Which node?", default));
    }

    [TestMethod, Description("T01: identical required-part descriptions may not repeat or overlap partitions.")]
    public void DuplicateOrOverlappingPartsFail()
    {
        Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled, Fulfilled]));
        Failed(InformationNeedNotFulfilled.Complete(Scope, [Open, Open]));
        Failed(InformationNeedPartiallyFulfilled.Complete(Scope, [Fulfilled], [Open with { Description = Fulfilled.Description }]));
    }

    [TestMethod, Description("T01/PRE02: invalid or duplicate source revisions cannot form an accepted result.")]
    public void InvalidScopeFails()
    {
        Failed(InformationNeedFulfilled.Complete(new(default, ReferenceTime), [Fulfilled]));
        Failed(InformationNeedFulfilled.Complete(new([Document, Document], ReferenceTime), [Fulfilled]));
        Failed(InformationNeedFulfilled.Complete(new([Document with { Text = null! }], ReferenceTime), [Fulfilled]));
        Failed(InformationNeedFulfilled.Complete(new([Document with { Reference = Source with { Locator = " " } }], ReferenceTime), [Fulfilled]));
        Failed(InformationNeedFulfilled.Complete(null!, [Fulfilled]));
        Failed(InformationNeedNotFulfilled.Complete(new([null!], ReferenceTime), [Open]));
    }

    [TestMethod, Description("T01/AT08: absent source or wrong revision cannot be cited in any case.")]
    public void ForeignAndWrongRevisionEvidenceFails()
    {
        foreach (var invalid in new[] { Passage with { SourceId = "unavailable" }, Passage with { Revision = "v2" } })
        {
            var claim = Statement with { Evidence = [invalid] };
            Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled with { Statements = [claim] }]));
            Failed(InformationNeedPartiallyFulfilled.Complete(Scope, [Fulfilled], [Open with { Context = [claim] }]));
            Failed(InformationNeedNotFulfilled.Complete(Scope, [Open with { Context = [claim] }]));
            Failed(InformationNeedClarificationRequired.Complete(Scope, "Which node?", [claim]));
        }
    }

    [TestMethod, Description("T01: reject negative/empty/out-of-bounds/overflow passage ranges.")]
    [DataRow(-1, 1)] [DataRow(0, 0)] [DataRow(0, -1)] [DataRow(1000, 1)] [DataRow(1, int.MaxValue)] [DataRow(int.MaxValue, int.MaxValue)]
    public void InvalidPassageRangeFails(int start, int length) => Failed(InformationNeedFulfilled.Complete(Scope,
        [Fulfilled with { Statements = [Statement with { Evidence = [Passage with { Start = start, Length = length }] }] }]));

    [TestMethod, Description("T01: source matches require exact supplied metadata and matching, nonempty relevance passages.")]
    public void InvalidSourceMatchFails()
    {
        foreach (var match in new[] { new SourceMatch(Source with { Locator = "forged:locator" }, [Passage]), new SourceMatch(Source, []), new SourceMatch(Source, default), new SourceMatch(Source with { Revision = "v2" }, [Passage]) })
            Failed(InformationNeedFulfilled.Complete(Scope, [Fulfilled with { Sources = [match], Statements = [] }]));
        var other = Document with { Reference = Source with { SourceId = "source-b" } };
        Failed(InformationNeedFulfilled.Complete(new([Document, other], ReferenceTime), [Fulfilled with { Sources = [new(other.Reference, [Passage])], Statements = [] }]));
    }

    [TestMethod, Description("POST07: completion must not mutate supplied source content.")]
    public void OriginalScopeIsPreserved()
    {
        var before = Scope.Sources;
        Complete<InformationNeedFulfilled>(InformationNeedFulfilled.Complete(Scope, [Fulfilled]));
        Assert.AreEqual(before, Scope.Sources);
        Assert.AreEqual("Node Lumen has port 7401.\n", Scope.Sources.Single().Text);
    }

    private static string Label(KnowledgeResult result) => result switch
    {
        InformationNeedFulfilled => "fulfilled", InformationNeedPartiallyFulfilled => "partial",
        InformationNeedNotFulfilled => "open", InformationNeedClarificationRequired => "clarification",
        null => throw new AssertFailedException("Invalid empty domain result")
    };
    private static KnowledgeResult Completed(ExecutionResult<KnowledgeResult> result) => result.Value is ExecutionCompleted<KnowledgeResult> complete
        ? complete.Output : throw new AssertFailedException($"Expected ExecutionCompleted; actual {result.Value?.GetType().Name ?? "empty"}");
    private static T Complete<T>(ExecutionResult<KnowledgeResult> result) where T : class => Completed(result).Value as T
        ?? throw new AssertFailedException($"Expected domain alternative {typeof(T).Name}");
    private static void Failed(ExecutionResult<KnowledgeResult> result) => Assert.IsTrue(result is ExecutionFailed, "Invalid structural input must be technical failure");
}
