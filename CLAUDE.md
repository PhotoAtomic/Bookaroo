# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

```powershell
dotnet build                             # build the solution (note: Bookaroo.slnx, not .sln)
dotnet test --filter Category!=Live      # normal test run (offline, mocked HTTP)
dotnet test --filter Category=Live       # real-network smoke test (free APIs + downloads, fake LLM)
dotnet test --filter "FullyQualifiedName~SlugHelperTests"   # single test class
dotnet run --project src/Bookaroo.Web    # start the Blazor app
```

Requires the .NET 10 SDK. `ANTHROPIC_API_KEY` / `OPENAI_API_KEY` env vars enable the real AI providers; the `fake` provider runs the whole pipeline offline.

## What Bookaroo does

Generates short educational papers (default ~2 pages, default language Italian) as PDFs: searches free sources (arXiv, Wikipedia, Semantic Scholar, Crossref, Gutenberg), downloads a local copy of each source used, has an LLM synthesize a scientific-paper-style document grounded in excerpts, and renders it with a clickable bibliography (each entry links to the local snapshot via relative path AND the original URL). A second mode: `GenerationRequest.Thesis` (optional) switches every prompt to *evaluation* — the user's idea is decomposed into claims, sources are gathered for AND against, and the conclusions must deliver an impartial verdict (supported / partially / contradicted / insufficient evidence). Output folder per paper: `papers/<slug>/{paper.pdf, paper.json, sources.json, references/NN-*.ext}` — designed to be portable.

## Architecture

Two projects: `src/Bookaroo.Core` (all logic, no ASP.NET deps) and `src/Bookaroo.Web` (Blazor Server UI). Tests in `tests/Bookaroo.Core.Tests` (xUnit + RichardSzalay.MockHttp).

The pipeline (`Core/Pipeline/PaperGenerator.GenerateAsync`) is the spine — everything else hangs off it:

1. **Plan queries** — AI call #0 (`SearchPlan`) turns the topic into 1-3 short English keyword queries (raw topics corrupt arXiv's `field:` syntax and mislead Crossref matching); falls back to the raw topic.
2. **Search** — all `ISourceProvider`s in parallel across the planned queries (`Core/Sources/*Provider.cs`); each wrapped in try/catch so a dead API means fewer candidates, never a failed job. Semantic Scholar retries 429s. Dedupe by id+normalized title, cap 30.
3. **Select** — AI call #1 (`SourceSelection`) picks the best N from metadata only, relevance over count; heuristic fallback if the call fails.
4. **OA resolve** — `UnpaywallResolver` upgrades DOI-bearing candidates without a direct download (paywalled Crossref/S2 landing pages) to a legal open-access PDF or repository page via api.unpaywall.org. Best effort, never throws.
5. **Snapshot** — `SnapshotService` downloads local copies into a temp dir (`papers/.tmp-<guid>`, atomic `Directory.Move` at the end). PDFs verified by `%PDF` magic + 30MB cap; web pages become script-free standalone HTML (SmartReader readability, Wikipedia REST HTML kept near-verbatim). arXiv downloads are serialized with 3s spacing (courtesy limit).
6. **Recompact** — failed downloads keep a manifest entry but successful sources are renumbered 1..K (files renamed to match) so the LLM can never cite a missing source. This invariant matters: `[n]` in the text, `sources.json` indices, and `references/NN-*` filenames must always agree.
7. **Excerpt** — `ExcerptExtractor` (PdfPig / AngleSharp), 70% head + 30% tail truncation; unreadable snapshot → falls back to the candidate's abstract.
8. **Synthesize** — AI call #2 returns a `PaperDocument`; stray citation indices are stripped both here and in the renderer.
9. **Render** — `PdfRenderer` (QuestPDF, Community license set in its static ctor). Bibliography text (`FormattedCitation`) is generated in C# by `CitationFormatter`, never by the LLM. `[n]` tokens become `SectionLink`s to `bib-n`; local-copy links are relative `Hyperlink`s with forward slashes (folder portability).

**AI abstraction**: everything goes through `Microsoft.Extensions.AI.IChatClient`. `Core/Ai/ChatClientFactory` maps provider name → client (`anthropic` via the Anthropic SDK's `AsIChatClient(model, maxTokens)`, `foundry` via `Anthropic.Foundry.AnthropicFoundryClient(new AnthropicFoundryApiKeyCredentials(apiKey, resourceName)).AsIChatClient(...)` for the Azure AI Foundry Anthropic-style endpoint — credentials from user secrets `Bookaroo:FoundryApiKey`/`FoundryResource`, `openai` via `GetChatClient().AsIChatClient()`, `ollama` via OllamaSharp which implements IChatClient directly, `fake` for offline). Structured output uses the `GetResponseAsync<T>()` extension via `StructuredAi.GetAsync<T>` (retry-with-error-appended loop). The `fake` provider routes plan/selection/synthesis by inspecting the requested JSON schema for a "queries"/"selected" property — if you add another structured call, extend that switch. "Lite" providers (ollama) get fewer sources / shorter excerpts via `ChatClientFactory.IsLite`.

**Web layer**: `JobManager` (singleton, one job at a time via `SemaphoreSlim`, `Changed` event) pushes progress to Blazor Interactive Server components — no polling. `Program.cs` anchors a relative `PapersDirectory` to ContentRoot (so `dotnet run` puts output in `src/Bookaroo.Web/papers/`) and serves it via a second `UseStaticFiles` mount at `/papers` (with `ServeUnknownFileTypes` for the snapshots). `PaperCatalog` rediscovers finished papers from disk — there is no database and in-flight jobs don't survive restarts by design.

## Conventions & gotchas

- Domain types are immutable records (`Core/Models`); mutate via `with`. `PaperDocument`/`SourceSelection` double as AI JSON schemas — property `[Description]` attributes feed the schema, keep them meaningful.
- JSON on disk is camelCase + string enums (converters on the enums). `paper.json`/`sources.json` are read back by `PaperCatalog`, so renaming model properties is a breaking change for existing paper folders.
- All slugs/filenames go through `SlugHelper` (Windows reserved names, length caps); paths in JSON and PDF links always use forward slashes.
- Free-API etiquette lives in the code: descriptive User-Agent (named HttpClient "bookaroo"), Crossref `mailto`, arXiv serialization. Don't remove these when refactoring.
- The `Live`-trait test is excluded from normal runs on purpose; run it when touching providers or SnapshotService.
