// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.JpegLs;
using static HyperCodecs.Tests.JpegLsTestStream;

namespace HyperCodecs.Tests;

/// <summary>Checks how a JPEG-LS stream's header segments, extended dimensions and scan order are resolved.</summary>
public sealed class JpegLsHeadersTests
{
    /// <summary>The size of the output buffer, which holds a few pixels.</summary>
    private const int BufferBytes = 64;

    /// <summary>The first byte of a four-byte field that no image can hold.</summary>
    private const byte TooLarge = 0x80;

    /// <summary>The second restart marker code, which a scan without restart intervals does not expect.</summary>
    private const byte RestartZero = 0xD0;

    /// <summary>A marker code that no part of the standard assigns.</summary>
    private const byte UnassignedMarker = 0x90;

    /// <summary>The preset type that the decoder does not support.</summary>
    private const byte UnsupportedPresetType = 2;

    /// <summary>The pixel that a grey sample of one decodes to.</summary>
    private static readonly byte[] GreyPixel = [1, 1, 1, byte.MaxValue];

    /// <summary>The pixel that the planar frame decodes to.</summary>
    private static readonly byte[] PlanarPixel = [Red, Green, Blue, byte.MaxValue];

    /// <summary>The two bytes of a field holding two.</summary>
    private static readonly byte[] TwoTwo = [0, 2];

    /// <summary>The four bytes of a field holding one.</summary>
    private static readonly byte[] FourOne = [0, 0, 0, 1];

    /// <summary>The three bytes of a field holding one.</summary>
    private static readonly byte[] ThreeOne = [0, 0, 1];

    /// <summary>The two bytes of a field holding one.</summary>
    private static readonly byte[] TwoOne = [0, 1];

    /// <summary>Checks that a stream that breaks the rules of the standard is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_StreamBreakingTheStandard_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] streams =
        [
            Join(StartOfImage, Frame(1, 1, RedGreenBlue), SingleScan(1), [SampleOne], EndOfImage),
            Join(StartOfImage, Frame(1, 1, RedGreenBlue), SingleScan(1), [SampleOne], SingleScan(1), [SampleOne], EndOfImage),
            Join(StartOfImage, Frame(1, 1, 1), Frame(1, 1, 1), SingleScan(1), [SampleOne], EndOfImage),
            Join(StartOfImage, [Prefix, ScanCode]),
            Grey(1, 0),
            Grey(1, 1, Oversize(TwoOne, TwoTwo)),
            Grey(0, 0, Oversize(TwoOne, TwoOne), Oversize(TwoOne, TwoOne)),
            Grey(1, 1, Segment(PresetCode)),
            Grey(0, 0, Segment(PresetCode, OversizeType, (byte)TwoOne.Length, 0, 1, 0)),
            Grey(0, 0, Oversize(TwoOne, [0, 0])),
            Grey(0, 0, Oversize(FourOne, [TooLarge, 0, 0, 0])),
            Grey(0, 0, Oversize([TooLarge, 0, 0, 0], FourOne)),
            Grey(0, 0, Oversize([1], [1])),
            Grey(1, 1, Segment(0xC0, 1)),
            Grey(0, 0, Segment(PresetCode, OversizeType)),
            Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), [SampleOne], Segment(UnassignedMarker, 0), EndOfImage),
            Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), [SampleOne], Segment(CommentCode, 0), EndOfImage),
            Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), [SampleOne], Segment(PresetCode, CodingParametersType), EndOfImage),
            Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), [SampleOne], Segment(PresetCode), EndOfImage),
            Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), [SampleOne], Segment(DefineHeightCode, 0, 0), EndOfImage),
            Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), [SampleOne], Segment(DefineHeightCode, TooLarge, 0, 0, 0), EndOfImage),
            Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), [SampleOne, Prefix, RestartZero], Segment(DefineHeightCode, 0, 1), EndOfImage),
            [Prefix, EndOfImageCode],
        ];
        foreach (var stream in streams)
        {
            await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that an HP colour transform or an unsupported preset type is reported as unsupported.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnsupportedTransformOrPreset_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        byte[][] streams =
        [
            Grey(1, 1, Segment(HpApplicationCode, (byte)'m', (byte)'r', (byte)'f', (byte)'x', 1)),
            Grey(1, 1, Segment(PresetCode, UnsupportedPresetType, 0)),
        ];
        foreach (var stream in streams)
        {
            await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<NotSupportedException>();
        }
    }

    /// <summary>Checks that extended dimensions, delayed heights and extra segments are accepted.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ValidHeaderVariants_ProducesTheImage(CancellationToken cancellationToken)
    {
        byte[][] streams =
        [
            Grey(0, 0, Oversize(ThreeOne, ThreeOne)),
            Grey(0, 0, Oversize(FourOne, FourOne)),
            Grey(1, 1, Oversize(TwoOne, TwoOne)),
            Grey(1, 1, Segment(HpApplicationCode, (byte)'m', (byte)'r', (byte)'f', (byte)'x', 0), Segment(HpApplicationCode, 1, 1)),
            Grey(1, 1, Segment(RestartIntervalCode, 0, 0), Segment(CommentCode, 0)),
            Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), [SampleOne], Oversize(TwoOne, TwoOne), EndOfImage),
            Join(StartOfImage, Frame(0, 1, 1), SingleScan(1), [SampleOne], Segment(DefineHeightCode, 0, 1), EndOfImage),
        ];
        foreach (var stream in streams)
        {
            var output = new byte[ImageSize.PixelBytes];
            await Assert.That(JpegLsImage.Decode(stream, output, cancellationToken)).IsEqualTo(new(1, 1));
            await Assert.That(output).IsEquivalentTo(GreyPixel);
        }
    }

    /// <summary>Checks that other segments between the scans of a planar frame are skipped.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SegmentsBetweenPlanarScans_AreSkipped(CancellationToken cancellationToken)
    {
        var stream = Join(
            StartOfImage,
            Frame(1, 1, RedGreenBlue),
            SingleScan(1),
            [SampleOne],
            Segment(ApplicationCode, Red, Green, Blue),
            SingleScan(Green),
            [SampleTwo],
            Segment(CommentCode, 0),
            SingleScan(Blue),
            [SampleThree],
            EndOfImage);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(JpegLsImage.Decode(stream, output, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(output).IsEquivalentTo(PlanarPixel);
    }
}
