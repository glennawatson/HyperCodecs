// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the first-layer fallback defined by T.801 M.9.2.2.</summary>
public sealed class Jpeg2000BaselineFallbackTests
{
    /// <summary>Reads only layer zero with or without composition instructions and fragmentation.</summary>
    /// <param name="scattered">Whether layer zero references a scattered codestream.</param>
    /// <param name="composed">Whether the file includes composition instructions.</param>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Load_JpxBaselineWithTwoCodestreams_RendersOnlyLayerZero(bool scattered, bool composed, CancellationToken token)
    {
        const int Width = 2;
        const byte Left = 17;
        const byte Right = 83;
        var size = new ImageSize(Width, 1);
        var first = EncodeGray([Left, Right], size, token);
        var second = EncodeGray([byte.MaxValue, 0], size, token);
        var source = JpxBaselineFallbackInput.Wrap(first, second, size, scattered, composed);

        var scratchBytes = Jpeg2000Decoder.GetCodestreamScratchByteCount(source, token);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, new byte[scratchBytes], [], token);
        var matches = metadata.Codestream.SequenceEqual(first);
        var image = ImageDecoders.Load(source, token);

        await Assert.That(scratchBytes).IsEqualTo(scattered ? first.Length : 0);
        await Assert.That(matches).IsTrue();
        await Assert.That(image.Size).IsEqualTo(size);
        await Assert.That(image.Pixels.Span.SequenceEqual([Left, Left, Left, byte.MaxValue, Right, Right, Right, byte.MaxValue])).IsTrue();
    }

    /// <summary>Encodes one complete grayscale codestream for the container fixture.</summary>
    /// <param name="pixels">The grayscale samples.</param>
    /// <param name="size">The codestream dimensions.</param>
    /// <param name="token">Cancels fixture encoding.</param>
    /// <returns>The codestream bytes.</returns>
    private static byte[] EncodeGray(ReadOnlySpan<byte> pixels, ImageSize size, CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(pixels, new(size, 1, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, output, token);
        return output.WrittenSpan.ToArray();
    }
}
