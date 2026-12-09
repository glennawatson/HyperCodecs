// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.JpegLs;
using static HyperCodecs.Tests.JpegLsTestStream;

namespace HyperCodecs.Tests;

/// <summary>Checks the recognition of JPEG-LS streams and the search for the end of a coded scan.</summary>
public sealed class JpegLsMarkersTests
{
    /// <summary>The number of coded bytes that is longer than one search block.</summary>
    private const int LongScan = 20_000;

    /// <summary>The second byte of an escaped prefix.</summary>
    private const byte Stuffing = 0x00;

    /// <summary>A byte after a prefix that is not a marker code.</summary>
    private const byte NotMarker = 0x7F;

    /// <summary>The first restart marker code.</summary>
    private const byte FirstRestart = 0xD0;

    /// <summary>The last restart marker code.</summary>
    private const byte LastRestart = 0xD7;

    /// <summary>The marker code of a frame that is not JPEG-LS.</summary>
    private const byte BaselineFrame = 0xC0;

    /// <summary>The length of a segment that cannot hold its own length field.</summary>
    private const byte ZeroLength = 0x00;

    /// <summary>Checks that only a stream whose frame is JPEG-LS and follows permitted segments is recognized.</summary>
    /// <param name="cancellationToken">Cancels inspection.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Matches_PermittedSegmentsBeforeTheFrame_ReturnsTrue(CancellationToken cancellationToken)
    {
        var frame = Frame(1, 1, 1);
        byte[][] streams =
        [
            Join(StartOfImage, frame),
            Join(StartOfImage, Segment(CommentCode, 0), frame),
            Join(StartOfImage, Segment(ApplicationCode, 1), frame),
            Join(StartOfImage, Segment(PresetCode, CodingParametersType), frame),
            Join(StartOfImage, Segment(RestartIntervalCode, 0, 0), frame),
        ];
        foreach (var stream in streams)
        {
            await Assert.That(JpegLsImage.Matches(stream, cancellationToken)).IsTrue();
        }
    }

    /// <summary>Checks that streams that are not JPEG-LS, or are cut short, are not recognized.</summary>
    /// <param name="cancellationToken">Cancels inspection.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Matches_OtherOrDamagedStreams_ReturnsFalse(CancellationToken cancellationToken)
    {
        byte[][] streams =
        [
            [],
            StartOfImage,
            [Prefix, EndOfImageCode],
            Join(StartOfImage, Segment(BaselineFrame, 1)),
            Join(StartOfImage, [Prefix, ApplicationCode, ZeroLength, ZeroLength]),
            Join(StartOfImage, [Prefix, Prefix]),
            Join(StartOfImage, [Prefix, Stuffing]),
            Join(StartOfImage, [Prefix]),
            Join(StartOfImage, [Red, Green]),
        ];
        foreach (var stream in streams)
        {
            await Assert.That(JpegLsImage.Matches(stream, cancellationToken)).IsFalse();
        }
    }

    /// <summary>Checks that the end of a scan is found past escapes, restart markers and long runs of bytes.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_DelayedHeightAfterAwkwardScanData_FindsTheMarker(CancellationToken cancellationToken)
    {
        byte[][] scans =
        [
            new byte[LongScan],
            [SampleOne, Prefix, Stuffing, SampleOne],
            [SampleOne, Prefix, NotMarker],
            [SampleOne, Prefix, FirstRestart, SampleOne, Prefix, LastRestart],
        ];
        foreach (var scan in scans)
        {
            var stream = Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), scan, Segment(DefineHeightCode, 0, 1), EndOfImage);
            await Assert.That(JpegLsImage.GetSize(stream, cancellationToken)).IsEqualTo(new(1, 1));
        }
    }

    /// <summary>Checks that a delayed height with no marker after the scan is refused.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_ScanWithoutTerminatingMarker_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] scans = [[], [SampleOne], [SampleOne, SampleOne], [SampleOne, Prefix]];
        foreach (var scan in scans)
        {
            var stream = Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), scan);
            await Assert.That(() => JpegLsImage.GetSize(stream, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a missing start of image, a bad segment length and a missing end marker are refused.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BadFramingOfTheStream_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] streams =
        [
            [],
            [Prefix],
            Grey(1, 1, [Prefix, ApplicationCode, ZeroLength, byte.MaxValue]),
            Join(StartOfImage, Frame(1, 1, 1), SingleScan(1), [SampleOne]),
        ];
        foreach (var stream in streams)
        {
            await Assert.That(() => JpegLsImage.Decode(stream, new byte[ImageSize.PixelBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }
}
