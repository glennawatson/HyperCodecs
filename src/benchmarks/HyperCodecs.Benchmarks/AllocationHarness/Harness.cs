// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace AllocationHarness;

/// <summary>
/// Runs the benchmarks for allocation tracing without BenchmarkDotNet's process and build for each benchmark: the
/// generated <see cref="GeneratedCases"/> list calls every benchmark directly, in this one process. Allocations are
/// deterministic, so each benchmark gets one launch, one warm-up call and one measured window.
/// </summary>
internal static class Harness
{
    /// <summary>The marker for the filter argument.</summary>
    private const string FilterOption = "--filter";

    /// <summary>Runs the benchmarks whose names match the filters in the arguments.</summary>
    /// <param name="args">The arguments: <c>--alloc</c>, and <c>--filter</c> followed by globs.</param>
    /// <param name="output">Where progress and failures are written.</param>
    /// <returns>0 when every benchmark ran, 1 when one failed or none matched.</returns>
    internal static async Task<int> RunAsync(string[] args, TextWriter output)
    {
        var filterAt = Array.IndexOf(args, FilterOption);
        var filters = filterAt < 0 ? [] : args[(filterAt + 1)..].Where(static a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
        var all = new List<CaseEntry>();
        GeneratedCases.Add(all);
        var cases = all.Where(entry => filters.Length == 0 || Array.Exists(filters, filter => GlobMatches(filter, entry.FilterName))).ToList();
        await output.WriteLineAsync($"Allocation harness: {cases.Count} benchmark(s).");
        var failed = 0;
        foreach (var entry in cases)
        {
            try
            {
                await entry.Run();
            }
            catch (Exception exception)
            {
                failed++;
                await output.WriteLineAsync($"FAILED {entry.Name}: {exception.GetType().Name}: {exception.Message}");
            }
        }

        await output.WriteLineAsync($"Allocation harness finished: {cases.Count - failed} ran, {failed} failed.");
        return cases.Count == 0 || failed != 0 ? 1 : 0;
    }

    /// <summary>Checks a name against a case-insensitive glob where <c>*</c> matches any run and <c>?</c> one character.</summary>
    /// <param name="glob">The glob.</param>
    /// <param name="name">The name.</param>
    /// <returns>Whether the whole name matches.</returns>
    private static bool GlobMatches(ReadOnlySpan<char> glob, ReadOnlySpan<char> name)
    {
        // Greedy matching that backtracks only to the last star, which is linear enough for benchmark names.
        var at = 0;
        var from = 0;
        var star = -1;
        var resume = 0;
        while (from < name.Length)
        {
            if (at < glob.Length && (glob[at] == '?' || char.ToUpperInvariant(glob[at]) == char.ToUpperInvariant(name[from])))
            {
                at++;
                from++;
            }
            else if (at < glob.Length && glob[at] == '*')
            {
                star = at;
                at++;
                resume = from;
            }
            else if (star >= 0)
            {
                at = star + 1;
                resume++;
                from = resume;
            }
            else
            {
                return false;
            }
        }

        while (at < glob.Length && glob[at] == '*')
        {
            at++;
        }

        return at == glob.Length;
    }
}
