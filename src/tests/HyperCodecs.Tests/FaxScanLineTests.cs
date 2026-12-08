// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks sequential fax runs can overwrite arbitrary pre-existing pixels and padding.</summary>
public sealed class FaxScanLineTests
{
    /// <summary>Generates short and long runs crossing byte boundaries under both bit polarities.</summary>
    /// <param name="cancellationToken">Cancels sampling and writing.</param>
    [Test]
    public void WriteSamples_GeneratedRuns_OverwriteEveryBit(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 513;
        const int Iterations = 256;
        Gen.SelectMany(Gen.Int[1, MaximumWidth], static width => Gen.Byte.Array[width]).Sample(
            source => MatchesReference(source, false, cancellationToken) && MatchesReference(source, true, cancellationToken),
            iter: Iterations,
            threads: 1);
    }

    /// <summary>Checks black and white runs independently against bit-by-bit placement.</summary>
    /// <param name="source">The generated colour and length controls.</param>
    /// <param name="blackIsOne">Whether one means black in the output row.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>Whether all bits, including padding, matched.</returns>
    private static bool MatchesReference(byte[] source, bool blackIsOne, CancellationToken cancellationToken)
    {
        const byte DirtyByte = 0xA5;
        const byte Colour = 0x80;
        const byte Length = Colour - 1;
        const int BitsPerByte = 8;
        cancellationToken.ThrowIfCancellationRequested();
        var expected = new byte[ImageSize.BilevelRowBytes(source.Length)];
        var output = new byte[expected.Length];
        output.AsSpan().Fill(DirtyByte);
        var line = new FaxScanLine(output, source.Length, blackIsOne);
        var start = 0;
        while (start < source.Length)
        {
            var code = source[start];
            var length = Math.Min((code & Length) + 1, source.Length - start);
            var black = (code & Colour) != 0;
            line.WriteSamples(length, black);
            var end = start + length;
            if (black == blackIsOne)
            {
                for (var bit = start; bit < end; bit++)
                {
                    expected[bit / BitsPerByte] |= (byte)(1 << (BitsPerByte - 1 - (bit % BitsPerByte)));
                }
            }

            start = end;
        }

        return output.AsSpan().SequenceEqual(expected);
    }
}
