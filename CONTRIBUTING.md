# Contributing to HyperCodecs

HyperCodecs implements media formats in managed C# for .NET 10 and .NET 11. You can help by fixing decoding and encoding bugs, adding a supported part of a standard, improving speed or memory use, or making the public API easier to use. If you are trying to use the library rather than change it, start with the [README](README.md).

## Find the right part of the project

| Area | Where to work |
| --- | --- |
| Shared contracts and helpers | `src/HyperCodecs` |
| Managed codecs and container formats | `src/HyperCodecs.Managed`, with audio, images, video and container code in their own folders |
| Windows and Android backends | `src/HyperCodecs.Platform.Windows` and `src/HyperCodecs.Platform.Android` |
| Linux sound and hardware video | `src/HyperCodecs.Platform.Linux` |
| Apple sound, hardware video and images | `src/HyperCodecs.Platform.Apple`, used by `HyperCodecs.Platform.Mac`, `.iOS`, `.tvOS` and `.MacCatalyst` |
| TUnit and CsCheck tests every system runs | `src/tests/HyperCodecs.Tests` |
| Tests of one system | `src/tests/HyperCodecs.Platform.Linux.Tests`, `.Windows.Tests`, `.Mac.Tests`, `.Apple.Tests` and `.Android.Tests` |
| Tests each of those systems runs against its own package | `src/tests/PlatformShared` and `PlatformImageShared` |
| BenchmarkDotNet workloads and the allocation harness | `src/benchmarks/HyperCodecs.Benchmarks` and `src/tools` |
| Benchmarks of one system | `src/benchmarks/HyperCodecs.Linux.Benchmarks`, `HyperCodecs.Mac.Benchmarks` and `HyperCodecs.Windows.Benchmarks`, with shared ones in `PlatformBenchmarks` |

`HyperCodecs.Managed` must work without any platform package or native library. Keep the public entry point with the format or media area it serves. For example, a new image writer may be called directly for format-specific options or through `ImageEncoders` for its default profile. The implementation folder should own the wire format, not the shared dispatch code.

## Work from the format specification

- Start with the standard or the publisher's format specification, not another codec's source. Name the edition and cite the relevant section near code that is not self-explanatory.
- State which profiles or sample layouts you support. Test the normal public entry point, and reject unsupported input rather than writing a file that looks valid but loses information without warning.
- Use independent tools to check interoperability where possible. Keep those tools out of the runtime dependency chain. Test exact bytes for wire details and decoded samples for round trips. Use CsCheck to vary inputs, dimensions and boundaries reproducibly.
- Generate small image samples in tests rather than committing binary image fixtures. Store image fixtures that need to be downloaded in a versioned `TestAssets` release with provenance and SHA-256 checksums. Use only files that can be redistributed under documented terms. Do not commit standards PDFs or private files. If you have the shared offline standards archive, start with its `../docs/HyperCodecs/README.md` index.

## Build and test

Use the .NET 11 SDK and install the .NET 10 runtime to run the tests for both targets. From the checkout:

```console
cd src
dotnet build HyperCodecs.slnx -v q --nologo
dotnet test --project "$PWD/tests/HyperCodecs.Tests/HyperCodecs.Tests.csproj" -v q --nologo
```

All platform projects build for plain .NET 10 and 11. Linux, Windows and macOS tests run on their own systems. The Android project runs its buffer and validation tests on desktop hosts. For Android changes, CI also boots an emulator and runs the instrumentation app. Only this app needs the Android workload.

To run the same tests locally, start an emulator or connect a device, set `ANDROID_SERIAL` to its serial number and run this from `src` with the Android workload installed.

```console
dotnet test --project "$PWD/tests/HyperCodecs.Platform.Android.Tests/HyperCodecs.Platform.Android.Tests.csproj" -p:AndroidDeviceTarget=net11.0-android37.0 -f net11.0-android37.0 -v q --nologo
```

For a focused run, add `-f net11.0` and pass `-- --treenode-filter '/*/*/ClassName/*'` after the test command. The solution uses Microsoft.Testing.Platform. Keep analyzers enabled and fix their findings in code. Optional hardware tests skip when the device or system library is unavailable. Changes that affect a platform-specific build also need verification on that target.

For line and branch coverage, run the tests with `-- --coverage --coverage-output-format cobertura`. Keep the original reports. To summarize coverage for the test environment, pass the individual Cobertura files to `dotnet run --file tools/ReportLocalCoverage.cs -- <report> [<report> ...]` with the same platform and device access as the tests. Only omit paths that need an unavailable platform or device. Managed codecs, shared helpers, platform probes and fallback paths still count.

Test and benchmark builds automatically fetch the [TestAssets-v1 release](https://github.com/glennawatson/HyperCodecs/releases/tag/TestAssets-v1), verify the fixtures against [`src/tests/ImageTestAssets.tsv`](src/tests/ImageTestAssets.tsv), and reuse the verified files on later builds. No separate setup is needed.

## Keep hot paths fast

Keep cancellation explicit and bound reads from untrusted files. Prefer spans and caller-owned or pooled scratch for hot paths. Reuse the existing kernels where their behavior matches the specification. Put .NET 11-only APIs in small `Compat` helpers with a .NET 10 fallback. Check both frameworks.

Add or update BenchmarkDotNet cases for new codecs and hot paths. Measure the current code and use EventPipe traces to identify where it spends time and allocates:

```console
dotnet run -c Release -f net11.0 --project benchmarks/HyperCodecs.Benchmarks -- --timing-only --filter '*RelevantBenchmark*'
dotnet run --file tools/AuditAllocations.cs -- '*RelevantBenchmark*'
```

For one system's benchmarks, name its project in `dotnet run --project`, and pass `--system Linux`, `--system Mac` or `--system Windows` to `AuditAllocations.cs`.

Report the measurements and what the inputs represent. A warm pooled workload does not describe first-call allocations or peak retained memory.

## Send a change

In the pull request, describe the user-visible change, the standards sections it implements, and what you verified. Note unsupported cases and any test that could not run. Put benchmark summaries with the change rather than committing raw traces or logs.

Use [private vulnerability reporting](SECURITY.md) for security issues. Contributions are released under the [MIT licence](LICENSE.md).
