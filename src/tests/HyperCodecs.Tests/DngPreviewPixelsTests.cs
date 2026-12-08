// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Dng;

namespace HyperCodecs.Tests;

/// <summary>Checks that preview row expansion preserves component order in vectors and the scalar tail.</summary>
public sealed class DngPreviewPixelsTests
{
    /// <summary>The width includes room for vectors and a scalar tail.</summary>
    private const int Width = 35;

    /// <summary>The number of red-green-blue source bytes per pixel.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>The offset of the third output color byte.</summary>
    private const int Blue = 2;

    /// <summary>The offset of the output alpha byte.</summary>
    private const int Alpha = 3;

    /// <summary>Expands both grayscale and red-green-blue preview rows against explicit red-green-blue-alpha order.</summary>
    /// <param name="channels">The number of encoded channels.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(RedGreenBlueChannels)]
    public async Task Expand_CompleteVectorsAndTail_WritesExactRedGreenBlueAlpha(int channels, CancellationToken cancellationToken)
    {
        var input = new byte[Width * channels];
        var output = new byte[new ImageSize(Width, 1).RedGreenBlueAlphaByteCount];
        var expected = new byte[output.Length];
        for (var index = 0; index < input.Length; index++)
        {
            input[index] = (byte)index;
        }

        for (var pixel = 0; pixel < Width; pixel++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = pixel * channels;
            var destination = pixel * ImageSize.PixelBytes;
            expected[destination] = input[source];
            expected[destination + 1] = input[channels == 1 ? source : source + 1];
            expected[destination + Blue] = input[channels == 1 ? source : source + Blue];
            expected[destination + Alpha] = byte.MaxValue;
        }

        DngPreviewPixels.Expand(input, output, Width, channels);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }
}
