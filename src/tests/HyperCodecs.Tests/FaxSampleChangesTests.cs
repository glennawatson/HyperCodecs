// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks packed fax scans across vector boundaries and into the final partial byte.</summary>
public sealed class FaxSampleChangesTests
{
    /// <summary>Searches uniform rows before and after changing a single sample anywhere in the packed input.</summary>
    /// <param name="cancellationToken">Cancels scanning.</param>
    [Test]
    public void Find_GeneratedLongRuns_StopsAtFirstChangeOrWidth(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 1_537;
        const int Iterations = 512;
        Gen.Select(
            Gen.Int[1, MaximumWidth],
            Gen.Int[0, FaxBits.ByteMask],
            Gen.Int[0, MaximumWidth],
            static (width, start, sample) => new SampleProbe(width, start, sample)).Sample(
            probe => MatchesUniformRun(probe, false, cancellationToken) && MatchesUniformRun(probe, true, cancellationToken),
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Checks a uniform run and then adds a change, including changes in padding.</summary>
    /// <param name="probe">The width, initial column and candidate change.</param>
    /// <param name="set">Whether the current color is represented by one.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>Whether the search returns the first visible change.</returns>
    private static bool MatchesUniformRun(SampleProbe probe, bool set, CancellationToken token)
    {
        var row = new byte[ImageSize.BilevelRowBytes(probe.Width)];
        row.AsSpan().Fill(set ? byte.MaxValue : (byte)0);
        if (FaxSampleChanges.Find(row, probe.Width, probe.Start, set, token) != probe.Width)
        {
            return false;
        }

        var change = probe.Sample % (row.Length * FaxBits.BitsPerByte);
        var bit = FaxBits.ByteMask - (change & FaxBits.ByteMask);
        row[change / FaxBits.BitsPerByte] ^= (byte)(1 << bit);
        var expected = change < probe.Start ? probe.Width : Math.Min(change, probe.Width);
        return FaxSampleChanges.Find(row, probe.Width, probe.Start, set, token) == expected;
    }

    /// <summary>The generated scan and its single candidate change.</summary>
    /// <param name="Width">The number of samples excluding padding.</param>
    /// <param name="Start">The first sample to inspect.</param>
    /// <param name="Sample">The candidate change before wrapping to the packed row.</param>
    private readonly record struct SampleProbe(int Width, int Start, int Sample);
}
