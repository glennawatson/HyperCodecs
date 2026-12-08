// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.JpegLs;
using static HyperCodecs.Tests.JpegLsTestStream;

namespace HyperCodecs.Tests;

/// <summary>Checks the validation of a JPEG-LS frame header.</summary>
public sealed class JpegLsFrameTests
{
    /// <summary>The size of the output buffer.</summary>
    private const int BufferBytes = 64;

    /// <summary>The precision of the test frames.</summary>
    private const byte EightBits = 8;

    /// <summary>A precision below the permitted range.</summary>
    private const byte OneBit = 1;

    /// <summary>A precision above the permitted range.</summary>
    private const byte SeventeenBits = 17;

    /// <summary>The sampling factors of a component with no subsampling.</summary>
    private const byte Unsampled = 0x11;

    /// <summary>The sampling factors of a subsampled component.</summary>
    private const byte Subsampled = 0x21;

    /// <summary>Checks that a frame header that is cut short, mislabelled or duplicated is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_InvalidFrameHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] frames =
        [
            Segment(FrameCode, EightBits, 0, 1),
            Segment(FrameCode, EightBits, 0, 1, 0, 1, 0),
            Segment(FrameCode, EightBits, 0, 1, 0, 1, 1, 1, Unsampled),
            Segment(FrameCode, OneBit, 0, 1, 0, 1, 1, 1, Unsampled, 0),
            Segment(FrameCode, SeventeenBits, 0, 1, 0, 1, 1, 1, Unsampled, 0),
            Segment(FrameCode, EightBits, 0, 1, 0, 1, 1, 1, Unsampled, 1),
            Segment(FrameCode, EightBits, 0, 1, 0, 1, (byte)RedGreenBlue.Length, Red, Unsampled, 0, Green, Unsampled, 0, Red, Unsampled, 0),
        ];
        foreach (var frame in frames)
        {
            var stream = Join(StartOfImage, frame, SingleScan(1), [SampleOne], EndOfImage);
            await Assert.That(() => JpegLsImage.GetSize(stream, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a frame with two components, or with subsampling, is reported as unsupported.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_TwoComponentsOrSubsampling_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        byte[][] frames =
        [
            Frame(1, 1, Red, Green),
            Segment(FrameCode, EightBits, 0, 1, 0, 1, 1, 1, Subsampled, 0),
        ];
        foreach (var frame in frames)
        {
            var stream = Join(StartOfImage, frame, SingleScan(1), [SampleOne], EndOfImage);
            await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Checks that a scan that names a component that the frame does not have is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ScanOfUnknownComponent_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var stream = Join(StartOfImage, Frame(1, 1, 1), SingleScan(Green), [SampleOne], EndOfImage);
        await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<InvalidDataException>();
    }
}
