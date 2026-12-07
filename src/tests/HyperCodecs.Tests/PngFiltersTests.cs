// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks Paeth reconstruction against PNG 2003 section 9.4.</summary>
public sealed class PngFiltersTests
{
    /// <summary>The filter byte identifying Paeth.</summary>
    private const byte Paeth = 4;

    /// <summary>Checks that the first row in each pass uses a zero upper row.</summary>
    /// <param name="filter">The predictor identifying Average or Paeth.</param>
    /// <param name="expected">The expected decoded bytes in hexadecimal.</param>
    /// <returns>A task that checks the reconstructed row.</returns>
    [Test]
    [Arguments((byte)3, "0A1423324355")]
    [Arguments(Paeth, "0A14283C5A78")]
    public async Task Undo_FirstRowInPass_UsesNoPreviousSamples(byte filter, string expected)
    {
        byte[] row = [0x0A, 0x14, 0x1E, 0x28, 0x32, 0x3C];
        PngFilters.Undo(filter, row, [], sizeof(ushort));
        await Assert.That(Convert.ToHexString(row)).IsEqualTo(expected);
    }

    /// <summary>Checks fractional tails, boundary pixels and wrapping independently of the PNG writer.</summary>
    /// <param name="stride">The number of independent byte lanes per pixel.</param>
    /// <param name="cancellationToken">Cancels the generated cases.</param>
    /// <returns>A task that checks all reconstructed bytes.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(6)]
    [Arguments(8)]
    public async Task Undo_PaethPixels_MatchesSpecification(int stride, CancellationToken cancellationToken)
    {
        const int MaximumWidth = 64;
        const int Cases = 256;
        var rows = Gen.Int[1, MaximumWidth].SelectMany(width =>
            Gen.Select(Gen.Byte.Array[width * stride], Gen.Byte.Array[width * stride], static (row, above) => new Sample(row, above)));
        var count = 0;
        rows.Sample(
            input =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                count++;
                var expected = Reconstruct(input.Row, input.Above, stride);
                PngFilters.Undo(Paeth, input.Row, input.Above, stride);
                return input.Row.AsSpan().SequenceEqual(expected);
            },
            seed: "0N0XIzNsQ0O2",
            iter: Cases,
            threads: 1);
        await Assert.That(count).IsGreaterThanOrEqualTo(Cases);
    }

    /// <summary>Applies the standard predictor formula, including the specified tie order.</summary>
    /// <param name="encoded">The filtered row.</param>
    /// <param name="above">The previous reconstructed row.</param>
    /// <param name="stride">The number of byte lanes per pixel.</param>
    /// <returns>The expected decoded samples.</returns>
    private static byte[] Reconstruct(byte[] encoded, byte[] above, int stride)
    {
        var result = new byte[encoded.Length];
        for (var offset = 0; offset < result.Length; offset++)
        {
            var left = offset < stride ? 0 : result[offset - stride];
            var corner = offset < stride ? 0 : above[offset - stride];
            var up = above[offset];
            var p = left + up - corner;
            var leftDistance = Math.Abs(p - left);
            var upDistance = Math.Abs(p - up);
            var cornerDistance = Math.Abs(p - corner);
            var predictor = upDistance <= cornerDistance ? up : corner;
            if (leftDistance <= Math.Min(upDistance, cornerDistance))
            {
                predictor = left;
            }

            result[offset] = unchecked((byte)(encoded[offset] + predictor));
        }

        return result;
    }

    /// <summary>A generated encoded row and its already reconstructed predecessor.</summary>
    /// <param name="Row">The bytes to reconstruct.</param>
    /// <param name="Above">The preceding row.</param>
    private readonly record struct Sample(byte[] Row, byte[] Above);
}
