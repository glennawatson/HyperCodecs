#!/usr/bin/env -S dotnet run --file
#:include CpuAuditSampleReader.cs
#:include CpuAuditBenchmarkProfile.cs
#:include CpuAuditMethodTime.cs
#:property TargetFramework=net11.0
#:package Microsoft.Diagnostics.Tracing.TraceEvent
#:property IsAotCompatible=false
#:property PublishAot=false

// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

// Reads the CPU sample traces the benchmarks write when run with BenchmarkDotNet's "--profiler EP" and reports where
// each measured operation spends its time. Given a baseline, it flags any benchmark, or any method taking a fair share
// of an operation, that got slower by more than the leeway: timings on shared machines move a few percent, so the
// default leeway is 5%. dotnet run --file src/tools/CompareBenchmarks.cs -- runs it.
// Several runs may be given, separated by commas, and are paired with the baseline runs in order; growth must show in
// every pair, so drift or a spike that disturbed one run does not count. dotnet run --file src/tools/CompareBenchmarks.cs -- runs the
// baseline and the change in the order A, B, B, A, so each pair ran side by side.
// Usage: dotnet run --file src/tools/CpuAudit.cs -- <traces> [--baseline <baseline traces>] [--leeway <percent>]
using System.Globalization;
using System.Text;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

return HyperCodecs.Scripts.CpuAudit.Run(args);

namespace HyperCodecs.Scripts
{
    /// <summary>
    /// Attributes the CPU samples taken while BenchmarkDotNet runs its measured iterations to the methods on their
    /// stacks, and turns each method's share of the samples into time per operation.
    /// </summary>
    internal static class CpuAudit
    {
        /// <summary>Nanoseconds in a microsecond.</summary>
        internal const double NanosecondsPerMicrosecond = 1000;

        /// <summary>The exit code when nothing grew past the leeway.</summary>
        private const int Success = 0;

        /// <summary>The exit code when something grew past the leeway.</summary>
        private const int Grew = 1;

        /// <summary>The exit code for bad arguments.</summary>
        private const int Usage = 2;

        /// <summary>The namespace prefix of the code under audit.</summary>
        private const string LibraryPrefix = "HyperCodecs.";

        /// <summary>The namespace prefix of the benchmark classes.</summary>
        private const string BenchmarkPrefix = "HyperCodecs.Benchmarks.";

        /// <summary>The option naming the baseline traces.</summary>
        private const string BaselineOption = "--baseline";

        /// <summary>The option setting the leeway, in percent.</summary>
        private const string LeewayOption = "--leeway";

        /// <summary>The default leeway, in percent.</summary>
        private const double DefaultLeeway = 5;

        /// <summary>The share of an operation a method must take to be reported or compared, in percent.</summary>
        private const double MinShare = 2;

        /// <summary>The least growth, as a share of the baseline operation, that counts, so tiny methods are not noise.</summary>
        private const double MinGrowthShare = 1;

        /// <summary>The methods listed per benchmark.</summary>
        private const int Listed = 12;

        /// <summary>A whole in percent.</summary>
        private const double Percent = 100;

        /// <summary>Entry point.</summary>
        /// <param name="args">The traces, and optionally the baseline and the leeway.</param>
        /// <returns>The exit code.</returns>
        internal static int Run(string[] args)
        {
            ArgumentNullException.ThrowIfNull(args);
            var output = Console.Out;
            if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal))
            {
                output.WriteLine("usage: cpu-audit <traces> [--baseline <baseline traces>] [--leeway <percent>]");
                return Usage;
            }

            var leeway = Option(args, LeewayOption) is { } text ? double.Parse(text, CultureInfo.InvariantCulture) : DefaultLeeway;
            var current = ReadRuns(args[0]);
            foreach (var benchmark in current[0])
            {
                Report(output, benchmark);
            }

            if (Option(args, BaselineOption) is not { } baselinePath)
            {
                return Success;
            }

            var grew = Compare(output, ReadRuns(baselinePath), current, leeway);
            output.WriteLine(grew == 0
                ? string.Create(CultureInfo.InvariantCulture, $"Nothing grew past the {leeway:0.#}% leeway.")
                : string.Create(CultureInfo.InvariantCulture, $"{grew} timing(s) grew past the {leeway:0.#}% leeway."));
            return grew == 0 ? Success : Grew;
        }

        /// <summary>Gets an option's value.</summary>
        /// <param name="args">The arguments.</param>
        /// <param name="name">The option.</param>
        /// <returns>The value, or <see langword="null"/> when absent.</returns>
        private static string? Option(string[] args, string name)
        {
            var at = Array.IndexOf(args, name);
            return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        }

        /// <summary>Reads the runs under one or more paths.</summary>
        /// <param name="paths">Trace files or folders, one per run, separated by commas.</param>
        /// <returns>Each run's benchmarks, in the order given.</returns>
        private static List<List<CpuAuditBenchmarkProfile>> ReadRuns(string paths)
        {
            var runs = new List<List<CpuAuditBenchmarkProfile>>();
            foreach (var path in paths.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var traces = Directory.Exists(path) ? Directory.GetFiles(path, "*.nettrace", SearchOption.AllDirectories) : [path];
                var run = new List<CpuAuditBenchmarkProfile>(traces.Length);
                foreach (var trace in traces)
                {
                    Read(trace, run);
                }

                run.Sort(static (a, b) => string.CompareOrdinal(a.Name, b.Name));
                runs.Add(run);
            }

            return runs;
        }

        /// <summary>Prints one benchmark's time per operation and its busiest methods.</summary>
        /// <param name="output">The report writer.</param>
        /// <param name="benchmark">The benchmark.</param>
        private static void Report(TextWriter output, CpuAuditBenchmarkProfile benchmark)
        {
            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{benchmark.Name}: {benchmark.MicrosecondsPerOperation:N3} us/op, {benchmark.Samples:N0} samples over {benchmark.Operations:N0} operations"));
            output.WriteLine("  with callees:");
            List(output, benchmark.Methods);
            output.WriteLine("  own code:");
            List(output, benchmark.Self);
        }

        /// <summary>Prints the busiest methods of a list.</summary>
        /// <param name="output">The report writer.</param>
        /// <param name="methods">The methods, busiest first.</param>
        private static void List(TextWriter output, List<CpuAuditMethodTime> methods)
        {
            var listed = 0;
            foreach (var method in methods)
            {
                if (listed == Listed || method.Share < MinShare)
                {
                    break;
                }

                listed++;
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    {method.Share:0.0}%  {method.MicrosecondsPerOperation:N3} us/op  {method.Name}"));
            }
        }

        /// <summary>
        /// Compares each benchmark and its busiest methods with the baseline, run by run: the first change run with the
        /// first baseline run, and so on. Taken in the order baseline, change, change, baseline, each pair ran side by
        /// side, so a machine that slows down over the runs moves both halves of a pair alike. Only growth past the
        /// leeway in every pair counts; a spike that disturbed one run shows in one pair only.
        /// </summary>
        /// <param name="output">The report writer.</param>
        /// <param name="baseline">The baseline runs.</param>
        /// <param name="current">The runs being checked.</param>
        /// <param name="leeway">The leeway, in percent.</param>
        /// <returns>The number of timings that grew past the leeway in every pair.</returns>
        private static int Compare(TextWriter output, List<List<CpuAuditBenchmarkProfile>> baseline, List<List<CpuAuditBenchmarkProfile>> current, double leeway)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Compared with the baseline run by run ({leeway:0.#}% leeway, growth must show in every pair):"));
            var grew = 0;
            foreach (var benchmark in current[0])
            {
                var pairs = Pairs(baseline, current, benchmark.Name);
                if (pairs.Count == 0)
                {
                    output.WriteLine($"  {benchmark.Name}: not in the baseline");
                    continue;
                }

                var changes = new List<double>(pairs.Count);
                var line = new StringBuilder().Append(CultureInfo.InvariantCulture, $"  {benchmark.Name}:");
                foreach (var (before, now) in pairs)
                {
                    var change = Change(before.MicrosecondsPerOperation, now.MicrosecondsPerOperation);
                    changes.Add(change);
                    _ = line.Append(CultureInfo.InvariantCulture, $"  {before.MicrosecondsPerOperation:N3} -> {now.MicrosecondsPerOperation:N3} us/op ({change:+0.0;-0.0}%)");
                }

                var slower = changes.TrueForAll(c => c > leeway);
                grew += slower ? 1 : 0;
                output.WriteLine(line.Append(slower ? "  SLOWER" : string.Empty));
                grew += CompareMethods(output, pairs, changes, leeway);
            }

            return grew;
        }

        /// <summary>Pairs a benchmark's runs: the first baseline run with the first run checked, and so on.</summary>
        /// <param name="baseline">The baseline runs.</param>
        /// <param name="current">The runs being checked.</param>
        /// <param name="name">The benchmark.</param>
        /// <returns>The pairs where both runs measured the benchmark.</returns>
        private static List<(CpuAuditBenchmarkProfile Before, CpuAuditBenchmarkProfile Now)> Pairs(
            List<List<CpuAuditBenchmarkProfile>> baseline,
            List<List<CpuAuditBenchmarkProfile>> current,
            string name)
        {
            var pairs = new List<(CpuAuditBenchmarkProfile Before, CpuAuditBenchmarkProfile Now)>();
            for (var i = 0; i < Math.Min(baseline.Count, current.Count); i++)
            {
                if (baseline[i].Find(b => b.Name == name) is { } before && current[i].Find(b => b.Name == name) is { } now)
                {
                    pairs.Add((before, now));
                }
            }

            return pairs;
        }

        /// <summary>
        /// Lists HyperCodecs methods that grew out of proportion in every pair: more than the leeway beyond the
        /// benchmark's own change, so a machine that ran slower does not make every method look worse. Runtime methods
        /// are left out: the JIT inlines them differently from build to build, which moves their samples between frames.
        /// </summary>
        /// <param name="output">The report writer.</param>
        /// <param name="pairs">The baseline and checked runs, pair by pair.</param>
        /// <param name="changes">The benchmark's own change in each pair, in percent.</param>
        /// <param name="leeway">The leeway, in percent.</param>
        /// <returns>The number of methods that grew.</returns>
        private static int CompareMethods(TextWriter output, List<(CpuAuditBenchmarkProfile Before, CpuAuditBenchmarkProfile Now)> pairs, List<double> changes, double leeway)
        {
            var grew = 0;
            foreach (var method in pairs[0].Now.Methods)
            {
                if (method.Share < MinShare)
                {
                    break;
                }

                if (!IsLibrary(method.Name))
                {
                    continue;
                }

                var (isNew, grewInEveryPair) = MethodGrowth(method.Name, pairs, changes, leeway);
                if (isNew)
                {
                    // A method the baseline did not have is often a rename or a split; the benchmark's own time says
                    // whether the work grew.
                    output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    new in profile ({method.Share:0.0}% of the operation)  {method.Name}"));
                    continue;
                }

                if (!grewInEveryPair)
                {
                    continue;
                }

                grew++;
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    GREW in every pair ({method.Share:0.0}% of the operation)  {method.Name}"));
            }

            return grew;
        }

        /// <summary>Decides how a method's time changed across the pairs.</summary>
        /// <param name="name">The method.</param>
        /// <param name="pairs">The baseline and checked runs, pair by pair.</param>
        /// <param name="changes">The benchmark's own change in each pair, in percent.</param>
        /// <param name="leeway">The leeway, in percent.</param>
        /// <returns>Whether the baseline lacked it, and whether it grew out of proportion in every pair.</returns>
        private static (bool IsNew, bool Grew) MethodGrowth(string name, List<(CpuAuditBenchmarkProfile Before, CpuAuditBenchmarkProfile Now)> pairs, List<double> changes, double leeway)
        {
            for (var i = 0; i < pairs.Count; i++)
            {
                var (before, now) = pairs[i];
                var old = before.Methods.Find(m => m.Name == name);
                var current = now.Methods.Find(m => m.Name == name);
                if (old is null || current is null)
                {
                    return (old is null, false);
                }

                var floor = before.MicrosecondsPerOperation * MinGrowthShare / Percent;
                if (current.MicrosecondsPerOperation - old.MicrosecondsPerOperation < floor
                    || Change(old.MicrosecondsPerOperation, current.MicrosecondsPerOperation) - Math.Max(changes[i], 0) <= leeway)
                {
                    return (false, false);
                }
            }

            return (false, true);
        }

        /// <summary>Gets whether a method is HyperCodecs code under audit, not a benchmark or the runtime.</summary>
        /// <param name="name">The method.</param>
        /// <returns><see langword="true"/> for library code.</returns>
        private static bool IsLibrary(string name) =>
            name.StartsWith(LibraryPrefix, StringComparison.Ordinal) && !name.StartsWith(BenchmarkPrefix, StringComparison.Ordinal);

        /// <summary>Gets the change from one value to another, in percent.</summary>
        /// <param name="was">The baseline value.</param>
        /// <param name="now">The value now.</param>
        /// <returns>The change; infinite when the baseline was zero and the value grew.</returns>
        private static double Change(double was, double now)
        {
            if (was > 0)
            {
                return (now - was) / was * Percent;
            }

            return now > 0 ? double.PositiveInfinity : 0;
        }

        /// <summary>Reads a trace's samples taken inside measured iterations.</summary>
        /// <param name="tracePath">The .nettrace file.</param>
        /// <param name="profiles">The destination for the benchmarks measured in the trace.</param>
        private static void Read(string tracePath, List<CpuAuditBenchmarkProfile> profiles)
        {
            var etlx = TraceLog.CreateFromEventPipeDataFile(tracePath);
            try
            {
                using var log = new TraceLog(etlx);
                CpuAuditSampleReader? reader = null;
                foreach (var data in log.Events)
                {
                    if (data.ProviderName == CpuAuditSampleReader.EngineSource && data.EventName == "Benchmark/Start")
                    {
                        AddProfile(reader, profiles);
                        reader = data.PayloadByName("benchmarkName") is string name ? new(name) : null;
                    }

                    reader?.Read(data);
                }

                AddProfile(reader, profiles);
            }
            finally
            {
                File.Delete(etlx);
            }
        }

        /// <summary>Records time per operation when the benchmark has measured calls and CPU samples.</summary>
        /// <param name="reader">The benchmark's samples, or null outside any benchmark.</param>
        /// <param name="profiles">The destination profiles.</param>
        private static void AddProfile(CpuAuditSampleReader? reader, List<CpuAuditBenchmarkProfile> profiles)
        {
            if (reader is not { Operations: > 0, Samples: > 0 })
            {
                return;
            }

            var perOperation = reader.Nanoseconds / NanosecondsPerMicrosecond / reader.Operations;
            profiles.Add(new(
                reader.Name,
                reader.Operations,
                reader.Samples,
                perOperation,
                Times(reader.Inclusive, reader.Samples, perOperation),
                Times(reader.Self, reader.Samples, perOperation)));
        }

        /// <summary>Turns sample counts into shares and time per operation, busiest first.</summary>
        /// <param name="counts">The samples per method.</param>
        /// <param name="samples">All the samples.</param>
        /// <param name="perOperation">The time per operation.</param>
        /// <returns>The methods.</returns>
        private static List<CpuAuditMethodTime> Times(Dictionary<string, long> counts, long samples, double perOperation)
        {
            var methods = new List<CpuAuditMethodTime>(counts.Count);
            foreach (var (name, count) in counts)
            {
                var share = (double)count / samples;
                methods.Add(new(name, share * Percent, share * perOperation));
            }

            methods.Sort(static (a, b) => b.Share.CompareTo(a.Share));
            return methods;
        }
    }
}
