#!/usr/bin/env -S dotnet run --file
#:include AllocationAuditJsonContext.cs
#:include AllocationAuditTraceReader.cs
#:include AllocationAuditBenchmarkAllocations.cs
#:include AllocationAuditTypeAllocations.cs
#:include AllocationAuditAllocationSite.cs
#:include AllocationAuditExplainedAllocation.cs
#:property TargetFramework=net11.0
#:package Microsoft.Diagnostics.Tracing.TraceEvent
#:property IsAotCompatible=false
#:property PublishAot=false

// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

// Reads the allocation traces the benchmarks write (alloc-{pid}.nettrace, traced from start-up so every allocation is
// sampled with its stack) and reports what HyperCodecs allocates per operation of each measured benchmark. Fails on
// any allocation src/benchmarks/allocations-explained.json does not explain, and, given a baseline, on any growth at all:
// allocations are deterministic, so memory gets no leeway. dotnet run --file src/tools/AuditAllocations.cs -- and
// dotnet run --file src/tools/CompareBenchmarks.cs -- run it.
// Usage: dotnet run --file src/tools/AllocationAudit.cs -- <traces> [explained.json] [--baseline <baseline traces>]
using System.Globalization;
using System.Text.Json;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

return HyperCodecs.Scripts.AllocationAudit.Run(args);

namespace HyperCodecs.Scripts
{
    /// <summary>
    /// Attributes the allocations in EventPipe traces to HyperCodecs methods, per operation of the measured
    /// workload. Only allocations made while BenchmarkDotNet runs its actual workload iterations count; set-up, warm-up
    /// and the harness are left out, and the operations those iterations ran turn the totals into bytes per operation.
    /// </summary>
    internal static class AllocationAudit
    {
        /// <summary>The exit code when every allocation is explained and nothing grew.</summary>
        private const int Success = 0;

        /// <summary>The exit code when an allocation is unexplained or grew.</summary>
        private const int Failed = 1;

        /// <summary>The exit code for bad arguments.</summary>
        private const int Usage = 2;

        /// <summary>How far from a whole count of objects per operation a site may measure and still be that count.</summary>
        private const double WholeSlack = 0.1;

        /// <summary>The option naming the baseline traces.</summary>
        private const string BaselineOption = "--baseline";

        /// <summary>Entry point.</summary>
        /// <param name="args">The traces, the optional explained allocations file and the optional baseline.</param>
        /// <returns>The exit code.</returns>
        internal static int Run(string[] args)
        {
            ArgumentNullException.ThrowIfNull(args);
            var output = Console.Out;
            var baselineAt = Array.IndexOf(args, BaselineOption);
            var positional = baselineAt >= 0 ? args[..baselineAt] : args;
            if (positional.Length == 0 || (baselineAt >= 0 && baselineAt + 1 >= args.Length))
            {
                output.WriteLine("usage: allocation-audit <traces> [explained.json] [--baseline <baseline traces>]");
                return Usage;
            }

            var explained = positional.Length > 1 ? LoadExplained(positional[1]) : [];
            var current = ReadAll(positional[0], explained);
            var failures = 0;
            foreach (var benchmark in current)
            {
                failures += Report(output, benchmark);
            }

            if (baselineAt >= 0)
            {
                failures += Compare(output, ReadAll(args[baselineAt + 1], explained), current);
            }

            output.WriteLine(failures == 0 ? "All library allocations are explained and none grew." : $"{failures} allocation problem(s).");
            return failures == 0 ? Success : Failed;
        }

        /// <summary>Reads every trace under a path.</summary>
        /// <param name="path">A trace file or a folder of them.</param>
        /// <param name="explained">The expected allocations.</param>
        /// <returns>The benchmarks, by name.</returns>
        /// <exception cref="InvalidDataException">No measured benchmark windows were found.</exception>
        private static List<AllocationAuditBenchmarkAllocations> ReadAll(string path, List<AllocationAuditExplainedAllocation> explained)
        {
            var traces = Directory.Exists(path) ? Directory.GetFiles(path, "*.nettrace", SearchOption.AllDirectories) : [path];
            var result = new List<AllocationAuditBenchmarkAllocations>(traces.Length);
            foreach (var trace in traces)
            {
                result.AddRange(Audit(trace, explained));
            }

            result.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
            if (result.Count == 0)
            {
                throw new InvalidDataException("No measured benchmark windows were found; nothing was measured.");
            }

            return result;
        }

        /// <summary>Loads the explained allocations.</summary>
        /// <param name="path">The JSON file.</param>
        /// <returns>The entries.</returns>
        private static List<AllocationAuditExplainedAllocation> LoadExplained(string path)
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize(stream, AllocationAuditJsonContext.Default.ListAllocationAuditExplainedAllocation) ?? [];
        }

        /// <summary>Prints one benchmark's allocation sites.</summary>
        /// <param name="output">The report writer.</param>
        /// <param name="benchmark">The benchmark.</param>
        /// <returns>The number of unexplained sites.</returns>
        private static int Report(TextWriter output, AllocationAuditBenchmarkAllocations benchmark)
        {
            var summary = string.Create(
                CultureInfo.InvariantCulture,
                $"{benchmark.Name}: {benchmark.BytesPerOperation:N1} B/op in {benchmark.Sites.Count} library site(s), {benchmark.Operations:N0} measured operations");
            output.WriteLine(summary);
            foreach (var type in benchmark.Types)
            {
                output.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"  type {type.BytesPerOperation:N1} B/op (+/- {type.ResolutionPerOperation:N1}), {type.ObjectsPerOperation:N2} objects/op"
                    + $"{(type.IsWhole ? string.Empty : " (amortised)")}  {type.Type}"));
            }

            var unexplained = 0;
            foreach (var site in benchmark.Sites)
            {
                var reason = site.Explanation?.Reason ?? "UNEXPLAINED";
                unexplained += site.Explanation is null ? 1 : 0;
                var line = string.Create(
                    CultureInfo.InvariantCulture,
                    $"  {site.BytesPerOperation:N1} B/op, {site.ObjectsPerOperation:N2} objects/op{(site.IsWhole ? string.Empty : " (amortised)")},  {site.Type}  in {site.Frame}  ({reason})");
                output.WriteLine(line);
            }

            return unexplained;
        }

        /// <summary>
        /// Compares each benchmark's allocations per operation with the baseline, type by type. The runtime reports
        /// allocations in batches per type, each with the stack of the last one, so totals per type are exact while the
        /// split between sites is not. A type allocated more often per operation fails, as does a type the baseline did
        /// not allocate; bytes may differ only within the batches the measurement started or ended inside.
        /// </summary>
        /// <param name="output">The report writer.</param>
        /// <param name="baseline">The baseline benchmarks.</param>
        /// <param name="current">The benchmarks being checked.</param>
        /// <returns>The number of benchmarks and types that grew.</returns>
        private static int Compare(TextWriter output, List<AllocationAuditBenchmarkAllocations> baseline, List<AllocationAuditBenchmarkAllocations> current)
        {
            output.WriteLine("Compared with the baseline, type by type (no leeway beyond the trace's own resolution):");
            var grew = 0;
            foreach (var benchmark in current)
            {
                var before = baseline.Find(b => b.Name == benchmark.Name);
                if (before is null)
                {
                    output.WriteLine($"  {benchmark.Name}: not in the baseline");
                    continue;
                }

                var lines = new List<string>();
                var types = CompareTypes(lines, before, benchmark);
                grew += types;
                output.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"  {benchmark.Name}: {before.BytesPerOperation:N1} -> {benchmark.BytesPerOperation:N1} B/op  {(types == 0 ? "no growth" : "GREW")}"));
                foreach (var line in lines)
                {
                    output.WriteLine(line);
                }
            }

            return grew;
        }

        /// <summary>Lists the types that grew or are new.</summary>
        /// <param name="output">Receives the report lines.</param>
        /// <param name="before">The baseline benchmark.</param>
        /// <param name="now">The benchmark being checked.</param>
        /// <returns>The number of types that grew or are new.</returns>
        private static int CompareTypes(List<string> output, AllocationAuditBenchmarkAllocations before, AllocationAuditBenchmarkAllocations now)
        {
            var grew = 0;
            foreach (var type in now.Types)
            {
                var old = before.Types.Find(t => t.Type == type.Type);
                if (Growth(old, type) is not { } reason)
                {
                    continue;
                }

                grew++;
                output.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"    {reason}: {old?.ObjectsPerOperation ?? 0:N2} -> {type.ObjectsPerOperation:N2} objects, {old?.BytesPerOperation ?? 0:N1} -> {type.BytesPerOperation:N1} B/op  {type.Type}"));
            }

            return grew;
        }

        /// <summary>Decides whether a type's allocations grew.</summary>
        /// <param name="old">The baseline totals, or <see langword="null"/> when the baseline did not allocate the type.</param>
        /// <param name="now">The totals now.</param>
        /// <returns>Why it grew, or <see langword="null"/> when it did not.</returns>
        private static string? Growth(AllocationAuditTypeAllocations? old, AllocationAuditTypeAllocations now)
        {
            if (old is null)
            {
                // A type allocated less than once per operation and within one batch may be a lazy cache filled once.
                return now.IsWhole || now.BytesPerOperation > now.ResolutionPerOperation ? "NEW" : null;
            }

            if (!old.IsWhole || !now.IsWhole)
            {
                // Allocated now and then, such as a growing buffer or a cache: its share depends on how many operations ran.
                return null;
            }

            if (now.ObjectsPerOperation > old.ObjectsPerOperation)
            {
                return "MORE OBJECTS";
            }

            return now.BytesPerOperation - old.BytesPerOperation > old.ResolutionPerOperation + now.ResolutionPerOperation ? "MORE BYTES" : null;
        }

        /// <summary>
        /// Reads a trace and groups the library allocations of each benchmark's measured iterations by type and method. A
        /// BenchmarkDotNet trace holds one benchmark; the allocation harness traces many in one process, each starting at
        /// its own benchmark marker.
        /// </summary>
        /// <param name="tracePath">The .nettrace file.</param>
        /// <param name="explained">The expected allocations.</param>
        /// <returns>The allocations of each benchmark the trace measured.</returns>
        private static List<AllocationAuditBenchmarkAllocations> Audit(string tracePath, List<AllocationAuditExplainedAllocation> explained)
        {
            var etlx = TraceLog.CreateFromEventPipeDataFile(tracePath);
            try
            {
                using var log = new TraceLog(etlx);
                var typeNames = new Dictionary<ulong, string>();
                var readers = new List<AllocationAuditTraceReader>();
                var reader = new AllocationAuditTraceReader(typeNames);
                foreach (var data in log.Events)
                {
                    if (reader.Name is not null && AllocationAuditTraceReader.StartsBenchmark(data))
                    {
                        readers.Add(reader);
                        reader = new(typeNames);
                    }

                    reader.Read(data);
                }

                readers.Add(reader);
                var result = new List<AllocationAuditBenchmarkAllocations>(readers.Count);
                foreach (var finished in readers)
                {
                    if (Summarise(finished, explained) is { } benchmark)
                    {
                        result.Add(benchmark);
                    }
                }

                return result;
            }
            finally
            {
                File.Delete(etlx);
            }
        }

        /// <summary>Groups one benchmark's sampled allocations by type and method.</summary>
        /// <param name="reader">The reader that followed the benchmark.</param>
        /// <param name="explained">The expected allocations.</param>
        /// <returns>The benchmark's allocations, or <see langword="null"/> when it measured nothing.</returns>
        private static AllocationAuditBenchmarkAllocations? Summarise(AllocationAuditTraceReader reader, List<AllocationAuditExplainedAllocation> explained)
        {
            if (reader.Name is null || reader.Operations == 0)
            {
                return null;
            }

            var sites = new List<AllocationAuditAllocationSite>(reader.Sites.Count);
            foreach (var ((type, frame), (count, bytes)) in reader.Sites)
            {
                sites.Add(Site((type, frame), (double)count / reader.Operations, (double)bytes / reader.Operations, Explain(explained, type, frame)));
            }

            sites.Sort(static (a, b) => b.BytesPerOperation.CompareTo(a.BytesPerOperation));
            var total = 0.0;
            foreach (var site in sites)
            {
                total += site.BytesPerOperation;
            }

            var types = new List<AllocationAuditTypeAllocations>(reader.Types.Count);
            foreach (var (type, (count, bytes, largest)) in reader.Types)
            {
                types.Add(TypeTotal(type, (double)count / reader.Operations, (double)bytes / reader.Operations, (double)largest / reader.Operations));
            }

            types.Sort(static (a, b) => b.BytesPerOperation.CompareTo(a.BytesPerOperation));
            return new(reader.Name, reader.Operations, total, sites, types);
        }

        /// <summary>
        /// Makes a site from its measured objects and bytes per operation. Code that allocates the same objects every
        /// operation measures within a sliver of a whole count; the sliver is the runtime batching samples across the
        /// edges of the measured iterations, so the count is rounded to the whole number and the bytes follow from the
        /// objects' average size. Other sites, such as a buffer that grows now and then, keep their measured share.
        /// </summary>
        /// <param name="key">The allocated type and the allocating method.</param>
        /// <param name="objects">The measured objects per operation.</param>
        /// <param name="bytes">The measured bytes per operation.</param>
        /// <param name="explanation">The explanation, or <see langword="null"/>.</param>
        /// <returns>The site.</returns>
        private static AllocationAuditAllocationSite Site((string Type, string Frame) key, double objects, double bytes, AllocationAuditExplainedAllocation? explanation)
        {
            var whole = Math.Round(objects);
            var isWhole = whole >= 1 && Math.Abs(objects - whole) <= WholeSlack;
            return isWhole
                ? new(key.Type, key.Frame, whole, Math.Round(whole * (bytes / objects)), true, explanation)
                : new(key.Type, key.Frame, objects, bytes, false, explanation);
        }

        /// <summary>Makes a type's totals, rounding a near-whole count of objects per operation as <see cref="Site"/> does.</summary>
        /// <param name="type">The type.</param>
        /// <param name="objects">The measured objects per operation.</param>
        /// <param name="bytes">The measured bytes per operation.</param>
        /// <param name="resolution">The bytes per operation of the largest batch.</param>
        /// <returns>The totals.</returns>
        private static AllocationAuditTypeAllocations TypeTotal(string type, double objects, double bytes, double resolution)
        {
            var whole = Math.Round(objects);
            var isWhole = whole >= 1 && Math.Abs(objects - whole) <= WholeSlack;
            return new(type, isWhole ? whole : objects, bytes, resolution, isWhole);
        }

        /// <summary>Finds the explanation of an allocation.</summary>
        /// <param name="explained">The expected allocations.</param>
        /// <param name="type">The allocated type.</param>
        /// <param name="frame">The allocating method.</param>
        /// <returns>The explanation, or <see langword="null"/>.</returns>
        private static AllocationAuditExplainedAllocation? Explain(List<AllocationAuditExplainedAllocation> explained, string type, string frame)
        {
            foreach (var entry in explained)
            {
                if (type.StartsWith(entry.Type, StringComparison.Ordinal) && frame.StartsWith(entry.Frame, StringComparison.Ordinal))
                {
                    return entry;
                }
            }

            return null;
        }
    }
}
