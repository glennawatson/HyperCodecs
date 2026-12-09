// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Matroska;

namespace HyperCodecs.Tests;

/// <summary>Tests the arguments that the Matroska video encoder refuses.</summary>
public sealed partial class MatroskaVideoEncoderTests
{
    /// <summary>The width of the test track.</summary>
    private const int ArgumentWidth = 16;

    /// <summary>The height of the test track.</summary>
    private const int ArgumentHeight = 16;

    /// <summary>A codec number that no codec has.</summary>
    private const int UnknownCodec = 99;

    /// <summary>The bytes of a coded frame.</summary>
    private const int FrameBytes = 4;

    /// <summary>Checks that a codec with no Matroska name is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_CodecWithoutAMapping_ThrowsArgumentOutOfRange() =>
        await Assert.That(static () => Write((MatroskaVideoCodec)UnknownCodec, [], [Frame(true)])).Throws<ArgumentOutOfRangeException>();

    /// <summary>Checks that private data is refused for a codec that has none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PrivateDataForACodecWithoutAny_ThrowsArgument() =>
        await Assert.That(static () => Write(MatroskaVideoCodec.Vp8, [1], [Frame(true)])).Throws<ArgumentException>();

    /// <summary>Checks that a first frame that is not a key frame is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_FirstFrameNotAKeyFrame_ThrowsArgument() =>
        await Assert.That(static () => Write(MatroskaVideoCodec.Vp8, [], [Frame(false)])).Throws<ArgumentException>();

    /// <summary>Checks that a Motion JPEG frame that is not marked as a key frame is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MotionJpegFrameNotAKeyFrame_ThrowsArgument() =>
        await Assert.That(static () => Write(MatroskaVideoCodec.MotionJpeg, [], [Frame(true), Frame(false)])).Throws<ArgumentException>();

    /// <summary>Writes a file with one codec.</summary>
    /// <param name="codec">The codec.</param>
    /// <param name="configuration">The private data.</param>
    /// <param name="frames">The frames.</param>
    private static void Write(MatroskaVideoCodec codec, byte[] configuration, MatroskaVideoFrame[] frames) =>
        MatroskaVideoEncoder.Encode(new(codec, ArgumentWidth, ArgumentHeight, configuration, TimeSpan.Zero), frames, new ArrayBufferWriter<byte>(), CancellationToken.None);

    /// <summary>Makes a frame.</summary>
    /// <param name="key">Whether it is a key frame.</param>
    /// <returns>The frame.</returns>
    private static MatroskaVideoFrame Frame(bool key) => new(new byte[FrameBytes], TimeSpan.Zero, key);
}
