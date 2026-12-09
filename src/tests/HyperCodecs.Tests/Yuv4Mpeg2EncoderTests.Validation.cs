// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Text;
using HyperCodecs.Video;

namespace HyperCodecs.Tests;

/// <summary>Checks the formats and writers that the YUV4MPEG2 encoder refuses, and the unknown field order.</summary>
public sealed partial class Yuv4Mpeg2EncoderTests
{
    /// <summary>A mode number that no mode has.</summary>
    private const int UndefinedMode = 99;

    /// <summary>The size of the span that a short writer gives.</summary>
    private const int ShortSpan = 8;

    /// <summary>The edge of the test frames.</summary>
    private const int FrameEdge = 2;

    /// <summary>Checks that a chroma mode that is not defined is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteHeader_UndefinedChroma_ThrowsArgumentOutOfRange() =>
        await Assert.That(static () => Yuv4Mpeg2Encoder.WriteHeader(Format((Yuv4Mpeg2Chroma)UndefinedMode, Yuv4Mpeg2Interlace.Progressive), new ArrayBufferWriter<byte>(), CancellationToken.None))
            .ThrowsExactly<ArgumentOutOfRangeException>();

    /// <summary>Checks that a field order that is not defined is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteHeader_UndefinedFieldOrder_ThrowsArgumentOutOfRange() =>
        await Assert.That(static () => Yuv4Mpeg2Encoder.WriteHeader(Format(Yuv4Mpeg2Chroma.Yuv444, (Yuv4Mpeg2Interlace)UndefinedMode), new ArrayBufferWriter<byte>(), CancellationToken.None))
            .ThrowsExactly<ArgumentOutOfRangeException>();

    /// <summary>Checks that an unknown field order is written as a question mark.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteHeader_UnknownFieldOrder_WritesAQuestionMark()
    {
        var output = new ArrayBufferWriter<byte>();
        Yuv4Mpeg2Encoder.WriteHeader(Format(Yuv4Mpeg2Chroma.Yuv444, Yuv4Mpeg2Interlace.Unknown), output, CancellationToken.None);
        await Assert.That(Encoding.ASCII.GetString(output.WrittenSpan)).IsEqualTo("YUV4MPEG2 W2 H2 F0:0 I? A0:0 C444\n");
    }

    /// <summary>Checks that a header that does not fit in the span the writer gives is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteHeader_WriterGivesAShortSpan_ThrowsInvalidOperation() =>
        await Assert.That(static () => Yuv4Mpeg2Encoder.WriteHeader(Format(Yuv4Mpeg2Chroma.Yuv444, Yuv4Mpeg2Interlace.Progressive), new ShortSpanBufferWriter(ShortSpan), CancellationToken.None))
            .ThrowsExactly<InvalidOperationException>();

    /// <summary>Makes a small format.</summary>
    /// <param name="chroma">The chroma mode.</param>
    /// <param name="interlace">The field order.</param>
    /// <returns>The format.</returns>
    private static Yuv4Mpeg2Format Format(Yuv4Mpeg2Chroma chroma, Yuv4Mpeg2Interlace interlace) => new(FrameEdge, FrameEdge, chroma, interlace, default, default);
}
