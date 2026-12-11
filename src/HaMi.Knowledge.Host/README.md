# HaMi Knowledge M1 host

Generated from the Foundation template; this development slice uses the
exact HaMi.Agentic and HaMi.Agentic.Maf 0.1.0-rc.5 packages and native .NET
Generic Host/DI. Build with the .NET 11 SDK selected by global.json and
trusted local package sources, using the checked-in lockfiles. The verified
RC.5 package feed is a local prerequisite; this repository does not publish it.

## Trusted configuration and operation

The CLI entry point uses scripted offline model responses. Supply an existing
empty DefinitionsDirectory, TrustedModulePaths:0 (absolute path of the admitted
Knowledge DLL), exactly one ScopeFile or DatabaseScopeFile, OfflineResponses
(script), Input, and AllowedCapabilities:0=knowledge for authorized execution.
ListOnly lists capabilities without executing. The allowlist is default-deny.

Mode selects the operation in trusted configuration:

- Agentic (also the default when Mode is omitted): native intent recognition
  and capability matching precede authorization and execution.
- KnowledgeQuery: explicitly declared knowledge operation. It binds the
  validated input to the actual offered Knowledge capability without intent
  or matching model requests. Authorization is still required. This is not
  an automatic fallback from Agentic mode.

The Knowledge execution path makes at most one assessment model request for
an admitted operation; it does not repair or retry the assessment. The
request-local passage protocol binds evidence to the exact projected source
revisions. Structural validation does not establish semantic truth.

ScopeFile contains a JSON KnowledgeScope with source metadata, text and
reference time. This is a bounded full-context control, not a second
retrieval engine. The projected scope may contain at most three sources.

For the bounded PostgreSQL slice, use DatabaseScopeFile instead of ScopeFile.
It contains Sources (an array of SourceReference records, not source bodies)
and ReferenceTime. The trusted operator supplies the metadata and exact
revision pairs. ConnectionStrings:Knowledge is supplied by the operator
(e.g. via the process environment, not source control). Only the existing
db.home.millmann.net:5432 / hami_knowledge / hami_knowledge_probe_reader
fixture with TLS VerifyFull is admitted. No connection is opened at
composition. The authorized operation reads the admitted revisions using
a single parameterized SELECT, at most three ranked hits, no writes. An
empty admitted scope does not open a database connection. Actual database
access requires a separately authorized run; offline model fixtures do not
make a configured database connection offline.

## Native provider composition

A trusted application may call KnowledgeHost.RunAsync(args, IChatClient)
or KnowledgeHost.RunAsync(args, IChatClient, CancellationToken) with its
explicitly selected, already configured client. Do not combine this with
OfflineResponses. There is no default real provider, provider discovery,
embedded credential, implicit model selection or automatic provider fallback.

- Ollama: supply the native IChatClient through the existing MEAI boundary.
- OpenAI Responses: explicitly wrap a native Responses IChatClient using
  KnowledgeProviderIntegration.AdaptOpenAI before passing it to the host.
  The adapter uses the named knowledge_assessment schema, the native strict
  schema option, verified native completion metadata and the assessment
  envelope. It does not create clients or add retry behavior.

The OpenAI-specific package references (Microsoft.Extensions.AI.OpenAI
11.1.0 and OpenAI 2.15.0) are in the host, not the Knowledge module or its
domain contracts. The Knowledge module uses MEAI abstractions. The pinned
OpenAI SDK marks the required Responses types experimental (OPENAI001);
the accepted exception is limited to KnowledgeProviderIntegration.cs.
Reverify that boundary on SDK upgrades.

The caller retains ownership of its native client and cancellation source
and is responsible for credentials, model selection and transport policy.
The OpenAI adapter does not dispose the supplied native client. A real
provider request requires explicit authorization.

## Execution and cancellation

The admitted Knowledge assembly is loaded from the explicit path; its
static factory creates the actual native RC.5 executor. The host authorizes
that exact executor/capability via AgentProcessing, not an outer executor
or an internally generated grant. Each host request owns a fresh executor.
Offline fixture and database scope use the same execution and result
validation path. Source contents confer no execution authority.

The caller token is checked before host configuration and linked with the
host's ApplicationStopping token for startup and request processing.
The token reaches the admitted context provider and model execution.
Shutdown uses its own native lifecycle budget; the host releases the
resources it owns, not the caller's client or cancellation source.
Request cancellation is distinct from technical failure, and late
cancellation does not reinterpret an accepted result.

The host reports processing status as RESULT and emits OUTPUT_CASE/OUTPUT
only for completed domain results. Exit 0 includes regular domain outcomes
and other regular terminal processing outcomes (including denial);
technical processing failures return 1, host/configuration failures return
2, and request cancellation returns 130.

## Verification boundary

The bounded development slice has offline regression, native provider
transport fixtures and host cancellation acceptance, including cancellation
after entry into an authorized context callback in both modes and Linux
SIGINT/SIGTERM. These are not a live PostgreSQL server-cancellation proof,
a Windows signal acceptance, a combined live database/model execution or
a complete semantic M1 acceptance. Private source and holdout evaluation
requires separate authorization and is not part of public CI.

The original Foundation template license notices remain intact.
