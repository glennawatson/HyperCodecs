// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the Radiance header variables and the packet layout of encoded scanlines.</summary>
public sealed class RadianceHeaderTests
{
    /// <summary>The number of linear samples in one RGB pixel.</summary>
    private const int Channels = 3;

    /// <summary>The number of identical black pixels before the bright one.</summary>
    private const int RunLength = 5;

    /// <summary>The width of the planar test row.</summary>
    private const int Width = 8;

    /// <summary>Rejects a header that assigns FORMAT twice.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_RepeatedFormatAssignment_Throws(CancellationToken cancellationToken)
    {
        var source = "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 1\n"u8.ToArray();
        await Assert.That(() => RadianceImages.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a header whose only format assignment names another pixel layout.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_UnknownFormat_Throws(CancellationToken cancellationToken)
    {
        var source = "#?RADIANCE\nFORMAT=32-bit_rle_xyze\n\n-Y 1 +X 1\n"u8.ToArray();
        await Assert.That(() => RadianceImages.GetSize(source, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Ends a repeated run before the packet limit when a different value follows it.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_RunShorterThanRow_WritesRunThenLiteral(CancellationToken cancellationToken)
    {
        var pixels = new float[Width * Channels];
        pixels[RunLength * Channels] = 1F;
        var output = new ArrayBufferWriter<byte>();
        RadianceImages.Encode(pixels, new(Width, 1), output, cancellationToken);

        byte[] expected =
        [
            .."#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 8\n"u8,
            0x02, 0x02, 0, 0x08,
            0x85, 0, 3, 0x80, 0, 0,
            0x88, 0,
            0x88, 0,
            0x85, 0, 3, 0x81, 0, 0,
        ];
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }
}
