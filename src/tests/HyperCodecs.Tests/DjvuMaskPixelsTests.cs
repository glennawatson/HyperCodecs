// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Djvu;

namespace HyperCodecs.Tests;

/// <summary>Verifies that the portable SIMD stencil agrees with scalar pixel selection.</summary>
public class DjvuMaskPixelsTests
{
    /// <summary>Checks every mask byte, including a final partial byte that has nonzero padding.</summary>
    /// <param name="color">Whether selected pixels come from a foreground plane or opaque black.</param>
    /// <param name="cancellationToken">Cancels expected row construction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CompositeRow_AllMasks_MatchesScalarStencil(bool color, CancellationToken cancellationToken)
    {
        const int ByteValues = byte.MaxValue + 1;
        const int Width = (ByteValues * DjvuMmr.PixelsPerByte) + 1;
        const uint BackgroundWord = 0xC9B49AE0;
        const uint ForegroundWord = 0x81CFFFA0;
        var masks = new byte[ByteValues + 1];
        for (var index = 0; index < masks.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            masks[index] = (byte)index;
        }

        masks[^1] = 0xAF;
        var actual = new uint[Width];
        var expected = new uint[Width];
        actual.AsSpan().Fill(BackgroundWord);
        expected.AsSpan().Fill(BackgroundWord);
        var foreground = color ? new uint[Width] : [];
        FillForeground(foreground, ForegroundWord, cancellationToken);

        DjvuMaskPixels.CompositeScalar(expected, foreground, masks);
        DjvuMaskPixels.CompositeRow(actual, foreground, masks);

        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Provides a different foreground word for each lane to expose lane swaps.</summary>
    /// <param name="foreground">The foreground plane to fill.</param>
    /// <param name="firstWord">The colour word at lane zero.</param>
    /// <param name="cancellationToken">Cancels expected row construction.</param>
    private static void FillForeground(Span<uint> foreground, uint firstWord, CancellationToken cancellationToken)
    {
        for (var index = 0; index < foreground.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreground[index] = firstWord + (uint)index;
        }
    }
}
