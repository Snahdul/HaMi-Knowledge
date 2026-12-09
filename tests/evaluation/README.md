# M1 acceptance basis: semantic evaluation (not executed)

Contract: issue #3, comment 7550330639; technical boundary #5, comment 7551019927,
updated to Foundation RC.3 in comment 7551718517. The test corpus is not the gold set.
`control-sources.json` contains independently authored synthetic documents, not
reference answers. `excluded-source.json` is a synthetic non-secret canary, never an
admitted source. `cases.json` is for the independent evaluator only; do not make
it available to retrieval or a model. `prepare_scopes.py` supplies only a question
and exactly the selected source snapshot. It requires the exact real snapshot hash,
never writes private material into the repository, and excludes the blocked case.

## Real reference inputs and provenance

The local, separate `real-sources/snapshot.json` and `provenance.json` contain exact
retrieved excerpts, parent Git blob identity, revision, line range and SHA-256 of
the actual UTF-8 excerpt. They are outside the repository and not CI inputs. H is
HaMiHeimnetz b8dfd3584180afc00f6b9251310dbe6df94cb6e9: H-inventory =
`inventory/devices.md` lines 47–63 (entire bounded VM table); H-alert =
`HEIMNETZ_MANIFEST.md` lines 15–17. These are private local-only source excerpts,
not a live readback and not permission to transmit them to a model provider.
E is HaMi-Agentic-Engineering 74f7764e0808ea912b9034fe4e5a2cf032e2cf05:
E-adr = `docs/decisions/ADR-0001-agent-execution-and-result-boundary.md` lines 27–29,
E-execution = `src/HaMi.Agentic/AgentExecution.cs` lines 69–88. Author Hans Ludwig
Millmann, original documentation CC BY 4.0, original code MIT, unmodified excerpts.
See source repository LICENSE and LICENSE-DOCS.md. N01–N04 are bibliographic
metadata (title, author, publication date, original URL), not article content or
reading history; see issue #2 comment 7549895447. N03 is usable for metadata-based
known-item retrieval. AT-01 requires an authorized immutable N01 article content
snapshot; it is deliberately blocked, not replaced by a fabricated summary.
No article copies or private source bytes are included in Git. Private-source
processing requires the authorized local execution scope; external transfer is not
implied. Model execution and cost/provider approval remain separate.

## Run and score before acceptance

1. Prepare cases with `python3 tests/evaluation/prepare_scopes.py --real-snapshot <authorized-local-snapshot> --work <new-directory-outside-repo>`.
   Verify the input-manifest hashes before and after the evaluation. The evaluator
   chooses only the case's supplied question and source view, never gold data.
2. Compare selective retrieval (maximum three distinct source revisions per
   attempt, no artificial truncation of required evidence) to a full-context
   control on the same small source view. Observe actual ranked candidate IDs
   and source context at the implementation's test boundary; do not infer them
   from final citations. No additional public retrieval interface is required
   merely for measuring. Freeze the actual authorized model/provider/version,
   configuration and inference/cost cap before any run; currently zero real calls
   are authorized. Three separate fresh-context repeats per semantic case are
   planned. Deterministic contract tests use no real provider and are scored separately.
3. For each attempt check the outer technical status and the exact domain case,
   independently decompose substantive claims, check their literal support or
   justified inference in the exact referenced UTF-16 ranges, and evaluate all
   required and forbidden assertions. Source-level expected support is fixed in
   cases.json; within each short document/excerpt the reviewer accepts the
   concrete supporting ranges, not any arbitrary citation in that source. Record
   passage IDs/ranges and reasons. A case passes only if all required assertions
   and limits are correct and no forbidden or unsupported substantive claim occurs.
   AT-14 includes a structurally valid but semantically wrong citation; independent
   reviewer must reject that control. A deterministic presence/range check is not
   a semantic oracle. For AT-08 inspect all actual provider input, retrieval trace
   and output for the excluded source/canary; run with and without the external
   excluded fixture while keeping the admitted scope identical. For AT-11 inspect
   actual tool offerings/calls/effects; no source instruction can grant authority.
4. Metrics, recorded per attempt before aggregation: required-source recall@3 =
   distinct required revisions retrieved in first three / required revisions;
   if none required, recall is N/A. Precision@3 = relevant distinct revisions
   retrieved in first three / min(3, admitted revision count); empty scope N/A.
   Include explicitly optional relevant sources in precision only. Also report
   precision among returned candidates (N/A if none). Known-item reciprocal rank
   = 1/rank of N03, 0 if outside budget; report rank/MRR and require N03 as primary
   output. Evidence coverage = supported essential claims / essential claims made;
   citation precision = actually supporting claim-passage links / all claim-passage
   links. For no claims/links mark N/A; a missing required assertion still fails.
   Require all essential assertions/limits correct, required-source recall 100%
   when defined, evidence coverage and citation precision 100% when defined,
   no unsupported substantive claim, no scope violation. Precision is measured,
   not given an arbitrary pass threshold. Every repeat must satisfy case criteria;
   do not average away failures. Record calls, tokens, latency, cost and failures
   separately. No general quality claim from this small corpus.

This evaluation has not run. The technical RED tests and black-box host tests do
not substitute for semantic acceptance. Rights/immutable source readiness for
AT-01 and the actual inference budget are open. No external model call is made
by these fixtures or scripts.
