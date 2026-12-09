// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decomposes level-shifted samples using the reversible 5/3 lifting steps of T.800 Annex F.4.</summary>
internal static class Jpeg2000Forward53
{
    /// <summary>The sample spacing between positions of the same parity and number of update shift bits.</summary>
    private const int Step = 2;

    /// <summary>Produces the packed LL, HL, LH and HH bands in place.</summary>
    /// <param name="plane">The tightly packed original tile component.</param>
    /// <param name="tile">The size of the component before decomposition.</param>
    /// <param name="levels">The number of dyadic decompositions.</param>
    /// <param name="token">Cancels between decompositions.</param>
    internal static void Decompose(Span<short> plane, ImageSize tile, int levels, CancellationToken token)
    {
        Span<Vector128<short>> columnScratch = stackalloc Vector128<short>[Jpeg2000Encoder.TileSide];
        var rowScratch = MemoryMarshal.Cast<Vector128<short>, short>(columnScratch)[..Jpeg2000Encoder.TileSide];
        var size = tile;
        for (var level = 0; level < levels && (size.Width > 1 || size.Height > 1); level++)
        {
            token.ThrowIfCancellationRequested();

            // The tile grid is aligned to 64 pixels, so each reduced grid starts on an even sample.
            if (size.Height > 1)
            {
                Columns(plane, tile.Width, size, columnScratch[..size.Height]);
            }

            if (size.Width > 1)
            {
                for (var row = 0; row < size.Height; row++)
                {
                    Row(plane.Slice(row * tile.Width, size.Width), rowScratch[..size.Width]);
                }
            }

            size = new((size.Width + 1) >> 1, (size.Height + 1) >> 1);
        }
    }

    /// <summary>Transforms and packs the vertical bands, using independent columns as vector lanes.</summary>
    /// <param name="plane">The tile component.</param>
    /// <param name="stride">The original row stride in coefficients.</param>
    /// <param name="size">The current LL rectangle.</param>
    /// <param name="scratch">One vector group across the active height.</param>
    private static void Columns(Span<short> plane, int stride, ImageSize size, Span<Vector128<short>> scratch)
    {
        var low = (size.Height + 1) >> 1;
        var column = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            for (; column <= size.Width - Vector128<short>.Count; column += Vector128<short>.Count)
            {
                ColumnGroup(plane[column..], stride, scratch[..low], scratch[low..]);
            }
        }

        var scalar = MemoryMarshal.Cast<Vector128<short>, short>(scratch)[..size.Height];
        for (; column < size.Width; column++)
        {
            var samples = plane[column..];
            SplitScalar(samples, stride, scalar[..low], scalar[low..], 0);
            LiftScalar(scalar[..low], scalar[low..]);
            for (var row = 0; row < scalar.Length; row++)
            {
                samples[row * stride] = scalar[row];
            }
        }
    }

    /// <summary>Transforms a vector of neighboring columns and writes the packed rows.</summary>
    /// <param name="source">The tile starting at the group's first column.</param>
    /// <param name="stride">The tile width.</param>
    /// <param name="low">Space for the even rows of the group.</param>
    /// <param name="high">Space for the odd rows of the group.</param>
    private static void ColumnGroup(Span<short> source, int stride, Span<Vector128<short>> low, Span<Vector128<short>> high)
    {
        var distance = stride * Step;
        for (var row = 0; row < low.Length; row++)
        {
            low[row] = Vector128.LoadUnsafe(in source[row * distance]);
        }

        for (var row = 0; row < high.Length; row++)
        {
            var next = low[Math.Min(row + 1, low.Length - 1)];
            high[row] = Vector128.LoadUnsafe(in source[(row * distance) + stride]) - ((low[row] + next) >> 1);
        }

        var rounding = Vector128.Create((short)Step);
        for (var row = 0; row < low.Length; row++)
        {
            var before = high[Math.Max(0, row - 1)];
            var after = high[Math.Min(row, high.Length - 1)];
            (low[row] + ((before + after + rounding) >> Step)).StoreUnsafe(ref source[row * stride]);
        }

        for (var row = 0; row < high.Length; row++)
        {
            high[row].StoreUnsafe(ref source[(low.Length + row) * stride]);
        }
    }

    /// <summary>Transforms one horizontal line and replaces it with the low and high bands.</summary>
    /// <param name="source">The current row.</param>
    /// <param name="scratch">The packed low and high workspace.</param>
    private static void Row(Span<short> source, Span<short> scratch)
    {
        var count = (source.Length + 1) >> 1;
        var low = scratch[..count];
        var high = scratch[count..];
        var done = Vector128.IsHardwareAccelerated ? SplitVectors(source, low, high) : 0;
        SplitScalar(source, 1, low, high, done);
        LiftScalar(low, high);
        scratch.CopyTo(source);
    }

    /// <summary>Deinterleaves complete vectors of sample pairs.</summary>
    /// <param name="source">The full row.</param>
    /// <param name="low">The even samples.</param>
    /// <param name="high">The odd samples.</param>
    /// <returns>The number of deinterleaved pairs.</returns>
    private static int SplitVectors(ReadOnlySpan<short> source, Span<short> low, Span<short> high)
    {
        var lanes = Vector128<short>.Count;
        var done = 0;
        for (; done <= high.Length - lanes; done += lanes)
        {
            var start = done * Step;
            var first = Vector128.LoadUnsafe(in source[start]).AsByte();
            var second = Vector128.LoadUnsafe(in source[start + lanes]).AsByte();
            VectorUnzip.Separate(first, second, sizeof(short), out var even, out var odd);
            even.AsInt16().StoreUnsafe(ref low[done]);
            odd.AsInt16().StoreUnsafe(ref high[done]);
        }

        return done;
    }

    /// <summary>Separates the remaining even and odd samples, including an unpaired last low sample.</summary>
    /// <param name="source">The row or column contents.</param>
    /// <param name="stride">The spacing between input samples.</param>
    /// <param name="low">The even sample positions.</param>
    /// <param name="high">The odd sample positions.</param>
    /// <param name="done">The already separated sample pairs.</param>
    private static void SplitScalar(ReadOnlySpan<short> source, int stride, Span<short> low, Span<short> high, int done)
    {
        for (; done < high.Length; done++)
        {
            var position = (done * Step) * stride;
            low[done] = source[position];
            high[done] = source[position + stride];
        }

        if (low.Length != high.Length)
        {
            low[^1] = source[(done * Step) * stride];
        }
    }

    /// <summary>Applies prediction and update with whole-sample symmetric extension.</summary>
    /// <param name="low">The even samples, then the low band.</param>
    /// <param name="high">The odd samples, then the high band.</param>
    private static void LiftScalar(Span<short> low, Span<short> high)
    {
        for (var index = 0; index < high.Length; index++)
        {
            var right = low[Math.Min(index + 1, low.Length - 1)];
            high[index] -= (short)((low[index] + right) >> 1);
        }

        for (var sampleIndex = 0; sampleIndex < low.Length; sampleIndex++)
        {
            var before = high[Math.Max(0, sampleIndex - 1)];
            var after = high[Math.Min(sampleIndex, high.Length - 1)];
            low[sampleIndex] += (short)((before + after + Step) >> Step);
        }
    }
}
