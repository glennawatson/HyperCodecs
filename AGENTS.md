# Project rules

- **Frozen collections are banned throughout this project.** Use `Dictionary` or `HashSet`, never `System.Collections.Frozen`, `FrozenDictionary`, `FrozenSet`, `ToFrozenDictionary`, or `ToFrozenSet`. The reusable library may run in a short-lived host. The global long-running-application exception does not apply here.

HyperCodecs is a NuGet package of sound and video containers and decoders written in managed C# for Linux, Windows and macOS. It is the codec layer that [HyperPDF](https://github.com/glennawatson/HyperPDF) plays media with. There are five packages: `src/HyperCodecs` (managed decoders and containers), `src/HyperCodecs.Imaging` (image manipulation on premultiplied frames), `src/HyperCodecs.Platform` (Windows, iOS, tvOS, Mac Catalyst and Android sound output and hardware video decoding), `src/HyperCodecs.Platform.Linux` (PulseAudio and VA-API) and `src/HyperCodecs.Mac` (the same for plain .NET on macOS).

## Base rules

These rules apply to every agent working in this repository. The project rules in the sections after this one add detail but never weaken them. The owner's latest instruction overrides any rule here: follow it, say which rule it conflicts with, and propose updating this file.

### Working

- Inspect the code and instructions, then finish the whole request. Make routine decisions yourself. Do not stop after a plan, an explanation or the easy part.
- Ask only when a material choice cannot be settled from the conversation, the repository or tool output, and name the exact decision.
- Do not invent approval gates, scope limits, version limits or extra tasks. Avoid unrelated refactors and new dependencies.
- Never weaken, reinterpret or bypass an explicit requirement to make a task easier. Report real conflicts.
- When a tool or check fails, find out why (the change, the environment or an existing problem) and fix it. Do not rerun a failed command without changing what made it fail.
- Treat an incomplete diagnostic as a measurement limit. Report what is known and unknown, then continue.
- Finish with the real outcome: what changed, what was verified, and any limits. Never claim a check that did not run, or promise later work with no way to do it.
- Work in the main thread. Use sub-agents only when the owner asks. When delegating, quote the owner's instruction exactly, pass these rules, and send partial work back to be finished.

### Scripts and tools

- Write scripts and programmatic file edits as C# file-based apps run with `dotnet run --file`. Use Roslyn for structural C# changes across many files.
- Do not use Python, Node.js, other scripting runtimes, or text-rewriting shell commands (`sed`, `awk`, `perl`) on this repository.
- Keep shell commands plain: no output redirection.
- Keep one-off programs, traces, screenshots, raw benchmark output and temporary fixtures outside the repository. Summarise the findings in the PR or issue.
- Some agent sandboxes mount placeholder dotfiles (`.gitmodules`, `.bashrc`, `.mcp.json` and similar) into the working tree. Check `git ls-files` before acting on an unexpected dotfile. Never commit or "fix" a placeholder.

### .NET

- .NET 11 is the default. Do not limit code to .NET 10 APIs.
- Every library, test and benchmark project targets `net10.0` and `net11.0`. Native AOT builds, published builds and single-file C# tools target `net11.0`.
- Where a package has target-specific `<Choose>` branches, use the newest stable .NET 10 Microsoft package for `net10.0` and the newest stable .NET 11 one for `net11.0`. Look the versions up on NuGet; never guess.
- CI installs only the .NET 11 SDK unless a job needs an older one.
- Never downgrade a framework, package or API to dodge a problem. Fix the cause or report the incompatibility.

### Cross-platform code

- Everything runs on Linux, Windows and macOS. Use managed, cross-platform APIs. Never drop a platform because it is harder.
- No P/Invoke, `NativeMethods` or `LibraryImport` without the owner's approval for that native boundary.
- No platform-specific packages (`System.Management`, `Microsoft.Win32.Registry`, `System.Drawing.Common`, the Windows Compatibility Pack, `Mono.Posix`) and no unguarded `[SupportedOSPlatform]` APIs. Guard Unix-only calls with `OperatingSystem` checks.

### Async and cancellation

- Never block: no `Thread.Sleep`, `.Result`, `.Wait()` or `GetAwaiter().GetResult()`.
- Pass `CancellationToken` explicitly through every read, parse, decode, render and write path. Never hide it in static, thread-static, `AsyncLocal` or other ambient state.
- Wait for an observable condition with `PeriodicTimer` or a `Task.Delay` loop bounded by a timeout, never a blind sleep.

### CI workflows

- Keep workflow shell steps to simple commands. No shell `if`, `case`, loops, arrays, command substitution, `&&` or `||`. YAML `if:` conditions are fine.
- Put parsing, file processing, signing, retries and version logic in one C# file-based app per CI action, run with `dotnet run --file`.

### Code, analyzers and verification

- Never grant `InternalsVisibleTo` to a production assembly. Tests and benchmarks may have it. Share code across production assemblies through a public API or an explicit `Compile Include`.
- Follow the analyzers and existing patterns. Name files and types after the exact operation they perform.
- Never weaken `.editorconfig` or the analyzers: no new `.editorconfig`, `NoWarn`, `#pragma`, `[SuppressMessage]`, `GlobalSuppressions` or lowered severity. Fix every error in code. If a rule truly cannot be met, stop and ask the owner. The one documented exception is the Snyk rule in the Implementation section below.
- Never use git submodules, `../` source references or copied source from another repository. Consume other libraries as NuGet packages.
- Comments explain non-obvious reasons at the statement they apply to. No change-history comments.
- Run tests from `./src` with `dotnet test --project PROJECT_PATH`, runner flags after `--`, never `--no-build`.
- Measure before claiming a performance change, and state the results and their limits.

### Git and pull requests

- Commit, push, open PRs, merge or release only when asked. Permission covers the named action and the steps it needs, never the steps after it.
- Never open a new PR while one is open in this repository. Push to the open PR's branch and update its title and body. Open a new PR only when asked, or when none is open.
- One PR per piece of work; no stacked or split PRs unless asked.
- Follow `.github/PULL_REQUEST_TEMPLATE.md`. Use `Closes #N` only for issues the PR fully resolves, otherwise `Refs #N`.
- Never close a PR unless told to.
- Write commit messages as Conventional Commits with a short bulleted body.
- Never add AI attribution: no `Co-authored-by` trailers, "Generated with" footers, session IDs or transcript links.

### Writing

- Lead with the answer or action, then the detail. Use headings for long text, numbered steps for procedures and tables for comparisons.
- Write plain English at about a Year 8 reading level: short sentences, active voice.
- Never use em dashes. Never use the word "corpus".
- Separate fact, inference and preference. Never ask the owner to run a check you can run yourself.

## Standards

Write and check each reader and writer against its published specification. Keep copies of standards and detailed format notes out of this repository. Where a specification is not freely published (AAC, MP3, MP4), check the result against files from an independent encoder and keep the MD5 or SHA-256 of the expected output beside the fixture.

## Performance

- Low allocations and low execution time are core requirements. Benchmark the current code, attribute CPU and allocation costs to their frames, and remove avoidable work without changing behavior. Trace again to find what remains. Compare revisions only when the owner asks.
- Do not judge performance from source code or subjective impressions. Overlapping timing error bars are inconclusive. Every decoder and container needs a benchmark.
- Measure allocations with EventPipe and `src/tools/AllocationAudit.cs`. Never use `MemoryDiagnoser`. Remove every measured allocation. Explain one in `src/benchmarks/allocations-explained.json` only after removing it has been exhausted or removing it shows a dramatic time penalty. Decoding a packet must not allocate once the buffers have grown to the stream's size.
- Look for fast paths that avoid the computation in the first place (early exits, caches, skipping unchanged work) before optimising the computation itself. Then consider SIMD.
- Run benchmarks and allocation audits as one set. Pass every filter to one invocation (`dotnet run --file src/tools/AuditAllocations.cs -- '*A*' '*B*'`, or BenchmarkDotNet's `--filter '*A*' '*B*'`) so the build and the run happen once; never loop over families with a separate `dotnet run` each.

## Implementation

- Put behaviour in focused static classes with helper methods that operate on records holding the state. Never grow one type and split it across partial files; `partial` is only for source generators. Callers compose the focused helpers directly; change the downstream code instead of adding a facade.
- Put classes, records, structs, and record structs that are more visible than `private` at namespace scope in their own files. Reuse an existing type if it fits. Otherwise use a scoped name, such as a prefix from the owning feature.
- **Static fields are allowed if, and only if, their state never changes after initialisation.** Keep fixed rule data and immutable lookup tables static rather than rebuilding them for every operation. A `readonly` reference does not make a mutable cache, pool or counter immutable. Mutable reusable state belongs to the caller's lifetime owner and is passed explicitly to helpers.
- Use sealed positional records for data snapshots and positional readonly record structs for small values. Use classes for genuinely mutable state, services and owned lifetimes, with encapsulated state and proper methods. Raw fields require a concrete need, such as native layout. Record collection equality follows the collection's own equality.
- Pass only the state each focused helper needs. Keep reusable buffers and mutable working state in the caller's owner; do not hide them in global storage or ambient state.
- Never use abstract classes or base classes. Pass a record, record struct, struct or class instead. The only exception is when a third-party or framework API forces it, such as deriving from System.Xml's `XmlNameTable`; say why in the type's doc comment.
- Never use value tuple types: not as return types, fields, parameters, collection elements, or `(a, b) = (b, a)` swaps. Name the shape with a positional record (`record struct` for small values, `record` for reference data). On hot paths, use readonly record structs that stay on the stack or in pooled arrays, so they allocate nothing.
- Keep deconstruction. Positional records deconstruct, so write `var (key, value) = entry;` wherever it reads better than member access.
- Every project targets `net10.0;net11.0`: the library, tests and benchmarks. The Roslyn generator for the benchmarks targets `netstandard2.0` because it loads into the compiler. Use `global.json`. Package versions belong in `Directory.Packages.props`.
- Shipped code must be trim and Native AOT safe. Avoid reflection and activation APIs that require unreferenced code.
- Write byte-first and span-based code on hot paths: pooled buffers, SIMD where measured to help, and early exits. Readers of untrusted files check every length and index against the data they hold and throw `InvalidDataException` for a stream that is not valid. Shared caches are thread-safe; publish them with `Volatile` or `Interlocked`, or guard them with a `Lock`.
- Use the newest .NET 11 APIs where they help. Keep every `#if NET11_0_OR_GREATER` branch in a small static helper in the project's `Compat/` folder, with the .NET 10 fallback behind the same signature. Feature code calls the helper.
- C# 15 is on: unions, `[with(...)]` collection arguments, `field`, `allows ref struct`. Unions compile on `net10.0` through a `UnionAttribute`/`IUnion` polyfill in `Compat/`. Use them only for reference-type cases, because value cases box.
- The package builds without runtime async (see `src/HyperCodecs/HyperCodecs.csproj`) so Mono hosts can load it; tests and benchmarks build with it.
- Analyzer habits:
  - Only 0, 1 and -1 inline; name other numbers as constants. Hex data tables are fine.
  - Keep methods small: complexity 10, cognitive complexity 15. Use table-driven dispatch.
  - No `x++` inside an expression.
  - Members of internal types are internal.
  - Use overloads, not optional parameters.
  - Braced switch sections.
  - Run `dotnet format analyzers --diagnostics <ids>` for mechanical fixes.
- `HyperCodecs` and `HyperCodecs.Managed` are managed C# only. Optional system image codecs belong in the platform project for that system: Windows Imaging Component, Apple ImageIO, and Android's system imaging APIs. A missing library or device returns a reason. Ask the owner before adding another native library. Managed codecs remain the default.
- Give every `LibraryImport` a `DefaultDllImportSearchPaths` attribute.
- Tests, committed scripts and docs never contain paths or assumptions specific to one machine (home folders, installed tools or profiles, local clones). Optional inputs come from an environment variable or PATH and skip with a reason when absent.
- Follow the analyzers and existing C# style. Document members, name constants and use explicit enum values. Fix warnings. For a security finding caused by deliberate, necessary image-format behavior, use a `SuppressMessage` on the narrowest affected member and document the same finding and justification in `.snyk`. Only add an active `.snyk` ignore if that scan supports an issue-specific entry. Do not exclude source files or suppress other warnings.
- Use .NET tools only. Use Roslyn for structural C# edits. Run single-file tools with `dotnet run --file`. Keep docs short. Add no attribution trailers or generated-by footers.

## Layout

- `src/HyperCodecs` is the small public core: the media and decoder contracts (`MediaTrack`, `MediaPacket`, `VideoDecoder`, `VideoFrame`, `IStreamingAudioOutput`, image sizes and formats) and the helpers the managed and platform projects share. It has no codecs.
- `src/HyperCodecs.Managed` holds the managed codecs. Codec source is grouped into `Audio/`, `Images/` and `Video/`, with a subfolder for each format. Container formats and common parsing helpers remain separate. `MediaContainers`, `AudioDecoders`, `VideoDecoders` and `HyperCodecs.Images.ImageDecoders` are the entry points. Existing audio and video API namespaces are unchanged.
- `src/HyperCodecs.Playback` is the media playback package: a player that keeps the picture in step with the sound, and SubRip captions. It uses only the public API of `HyperCodecs` and `HyperCodecs.Managed`.
- `src/HyperCodecs.Imaging` is the image manipulation package. It works on `ImageFrame`, a pooled, disposable frame of premultiplied RGBA pixels, through focused static operation classes, and uses only the public API of `HyperCodecs` and `HyperCodecs.Managed`.
- The platform project an app references decides its platform. `HyperCodecs.Platform.Windows`, `.Android`, `.Linux`, `.Mac`, `.iOS`, `.tvOS` and `.MacCatalyst` each declare the same type names (`PlatformAudioOutputs`, `PlatformVideoDecoders`, and `PlatformImageCodecs` where the system has image codecs). Do not add a registry, attribute, injected factory, empty stand-in or runtime operating system check to choose a backend.
- One project per assembly, no `Compile Include` sharing between production projects. `HyperCodecs.Platform.Apple` holds the Apple frameworks code (Audio Toolbox, VideoToolbox, ImageIO) once, and the Mac, iOS, tvOS and Mac Catalyst projects reference it.
- Each system has its own test and benchmark projects, and each test project uses TUnit's `RunOn` or `ExcludeOn` to say which systems it runs on. Shared platform tests live in `src/tests/PlatformShared` and shared benchmarks in `src/benchmarks/PlatformBenchmarks`. CI builds and tests `HyperCodecs.slnx` through the shared actions-common workflow only.
- `src/tests/HyperCodecs.Tests` holds the portable tests. `Fixtures/` holds short files from independent encoders, each with the checksum of the expected output.
- Image fixtures stay out of Git. Test and benchmark builds restore the pinned [TestAssets-v1 release](https://github.com/glennawatson/HyperCodecs/releases/tag/TestAssets-v1) into their intermediate directories and verify every file against `src/tests/ImageTestAssets.tsv`. For an offline build, pass `-p:ImageTestAssetArchive=/path/to/image-test-assets-v1.zip`. Keep the manifest and release version in `src/tests/ImageTestAssets.targets` in sync when updating the fixture bundle.
- `src/benchmarks/HyperCodecs.Benchmarks` holds the portable BenchmarkDotNet benchmarks and the allocation harness. `AuditAllocations.cs` takes `--system Linux|Mac|Windows` for the platform ones. `HyperCodecs.Benchmarks.Generator` lists the benchmarks for the harness so no reflection is needed.
- `src/tools` holds single-file C# tools: `AuditAllocations.cs` and `AllocationAudit.cs` for allocations, `CpuAudit.cs` for CPU traces, `CompareBenchmarks.cs` for a baseline comparison, and `RunBoundedTests.cs` for time-limited test runs.

## Verification

Keep `README.md` for users of the package and `CONTRIBUTING.md` for contributors. Keep agent-specific verification instructions here.

Always pass `-v q --nologo` (and `--no-restore` after the first build) to `dotnet build` and `dotnet test` to avoid console log bloat. Filter tests to the single class or method being worked on (`--treenode-filter`) until final verification. Never read the binary files under `src/tests/HyperCodecs.Tests/Fixtures` into context.

```console
dotnet build src/HyperCodecs.slnx -v q --nologo
dotnet test --solution src/HyperCodecs.slnx -v q --nologo
# one test project or filtered test; runner flags go after --; never --no-build
dotnet test --project "$PWD/src/tests/HyperCodecs.Tests/HyperCodecs.Tests.csproj" -f net11.0 -v q --nologo --no-restore -- --treenode-filter '/*/*/ClassName/*'
dotnet run -c Release -f net11.0 --project src/benchmarks/HyperCodecs.Benchmarks -- --filter '*RelevantBenchmark*'
dotnet run --file src/tools/AuditAllocations.cs -- '*RelevantBenchmark*'
dotnet pack src/HyperCodecs.slnx -c Release -o artifacts/nuget
```

Warnings are failures. Verify both target frameworks. TUnit uses Microsoft.Testing.Platform; runner arguments follow `--`. With SDK 11, use absolute paths for `--project`.

Continue authorised goal work through verification. Treat feedback as work to fix. Report concrete blockers and missing dependencies. Follow the user's current commit and publishing instructions.
