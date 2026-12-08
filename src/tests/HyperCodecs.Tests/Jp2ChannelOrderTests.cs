// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks that a JP2 channel definition can reorder colour components when no opacity is present.</summary>
public sealed class Jp2ChannelOrderTests
{
    /// <summary>The COLR payload that declares sRGB.</summary>
    private const byte SrgbEnumeration = 16;

    /// <summary>Reads the colours in reverse component order and leaves the image opaque.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ReversedColourChannels_SwapsRedAndBlue(CancellationToken token)
    {
        const byte Red = 0x11;
        const byte Green = 0x22;
        const byte Blue = 0x33;
        const int Width = 2;
        var raw = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(
            [Red, Green, Blue, Red, Green, Blue],
            new(new(Width, 1), Jpeg2000Header.ColorComponents, Jpeg2000SamplePrecision.ByteBits),
            Jpeg2000EncodingOptions.Default,
            raw,
            token);
        byte[] definition = [0, 3, 0, 0, 0, 0, 0, 3, 0, 1, 0, 0, 0, 2, 0, 2, 0, 0, 0, 1];
        var file = Jp2PaletteInput.WrapColor(raw.WrittenSpan, [1, 0, 0, 0, 0, 0, SrgbEnumeration], [], [], definition);
        var pixels = new byte[Width * ImageSize.PixelBytes];

        _ = ImageDecoders.Decode(file, pixels, token);

        await Assert.That(pixels.AsSpan(0, ImageSize.PixelBytes).SequenceEqual([Blue, Green, Red, byte.MaxValue])).IsTrue();
    }
}
