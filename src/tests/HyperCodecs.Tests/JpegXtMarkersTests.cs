// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG marker walk that finds JPEG XT boxes.</summary>
public sealed class JpegXtMarkersTests
{
    /// <summary>The number of zero bytes that exceeds one search chunk.</summary>
    private const int LongRun = 70_000;

    /// <summary>The temporary-marker code, which has no length field.</summary>
    private const byte TemporaryMarker = 0x01;

    /// <summary>The first restart marker code.</summary>
    private const byte RestartMarker = 0xD0;

    /// <summary>A marker length that is shorter than the length field itself.</summary>
    private const byte ShortLength = 1;

    /// <summary>A marker length that runs past the end of the data.</summary>
    private const byte LongLength = 0xFF;

    /// <summary>The application marker for comments from other tools.</summary>
    private const byte OtherApplication = 0xE0;

    /// <summary>An unrelated APP11 segment.</summary>
    private static readonly byte[] Unrelated = JpegXtRawSegments.Segment(JpegXtRawSegments.Application11, "XX"u8);

    /// <summary>A start-of-scan segment with no component data.</summary>
    private static readonly byte[] Scan = JpegXtRawSegments.Segment(JpegXtRawSegments.StartOfScan, []);

    /// <summary>Supplies codestreams that are not valid JPEG data after the first application marker.</summary>
    /// <returns>The codestreams.</returns>
    public static IEnumerable<Func<JpegXtCodestreamCase>> TruncatedCodestreams()
    {
        yield return static () => new("byte that is not a marker", Stream([0x00], Unrelated));
        yield return static () => new("fill bytes at the end", Stream(Unrelated, [0xFF, 0xFF]));
        yield return static () => new("no end of image", Stream(Unrelated));
        yield return static () => new("marker without a length", Stream(Unrelated, [0xFF, OtherApplication]));
        yield return static () => new("marker with a short length", Stream(Unrelated, [0xFF, OtherApplication, 0, ShortLength, 0]));
        yield return static () => new("marker with a long length", Stream(Unrelated, [0xFF, OtherApplication, 0, LongLength, 0]));
        yield return static () => new("scan without a following marker", Stream(Unrelated, Scan, [1, 1, 1]));
        yield return static () => new("scan ending in a stuffed byte", Stream(Unrelated, Scan, [0xFF, 0x00]));
        yield return static () => new("scan ending in a marker prefix", Stream(Unrelated, Scan, [0xFF]));
    }

    /// <summary>Supplies codestreams that are valid but carry no JPEG XT data.</summary>
    /// <returns>The codestreams.</returns>
    public static IEnumerable<Func<JpegXtCodestreamCase>> PlainCodestreams()
    {
        yield return static () => new("long run without a marker", Stream(new byte[LongRun]));
        yield return static () => new("long scan", Stream(Unrelated, Scan, new byte[LongRun], JpegXtRawSegments.EndOfImage.ToArray()));
        yield return static () => new("stuffed bytes and restarts in a scan", Stream(Unrelated, Scan, [1, 0xFF, 0x00, 1, 0xFF, RestartMarker, 1], JpegXtRawSegments.EndOfImage.ToArray()));
        yield return static () => new("standalone markers", Stream([0xFF, TemporaryMarker, 0xFF, 0xFF, RestartMarker], Unrelated, JpegXtRawSegments.EndOfImage.ToArray()));
        yield return static () => new("other application data", Stream(JpegXtRawSegments.Segment(JpegXtRawSegments.Application11, "J"u8), JpegXtRawSegments.EndOfImage.ToArray()));
    }

    /// <summary>Supplies the application payloads of older JPEG-HDR files.</summary>
    /// <returns>The payloads.</returns>
    public static IEnumerable<Func<JpegXtCodestreamCase>> LegacyHighDynamicRange()
    {
        yield return static () => Legacy("first Dolby marker", "DD\0\u0001"u8);
        yield return static () => Legacy("second Dolby marker", "DD\0\u0002"u8);
        yield return static () => Legacy("radiance marker", "HDR_RI "u8);
    }

    /// <summary>Rejects data that is not a JPEG.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_NotJpeg_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode("NOTJPEG"u8.ToArray(), output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects marker sequences that are cut short or malformed.</summary>
    /// <param name="codestream">The case.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(TruncatedCodestreams))]
    public async Task IsExtended_MalformedMarkers_ThrowsInvalidData(JpegXtCodestreamCase codestream, CancellationToken cancellationToken) =>
        await Assert.That(() => JpegXtImages.IsExtended(codestream.Codestream, cancellationToken)).Throws<InvalidDataException>();

    /// <summary>Walks the markers of valid files without finding any JPEG XT box.</summary>
    /// <param name="codestream">The case.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(PlainCodestreams))]
    public async Task IsExtended_PlainCodestream_ReturnsFalse(JpegXtCodestreamCase codestream, CancellationToken cancellationToken) =>
        await Assert.That(JpegXtImages.IsExtended(codestream.Codestream, cancellationToken)).IsFalse();

    /// <summary>Treats older JPEG-HDR markers as extensions that cannot be decoded here.</summary>
    /// <param name="codestream">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(LegacyHighDynamicRange))]
    public async Task Decode_LegacyHighDynamicRangeMarker_ThrowsNotSupported(JpegXtCodestreamCase codestream, CancellationToken cancellationToken)
    {
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(JpegXtImages.IsExtended(codestream.Codestream, cancellationToken)).IsTrue();
        await Assert.That(() => JpegXtImages.Decode(codestream.Codestream, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Joins marker segments after the start-of-image marker.</summary>
    /// <param name="parts">The segments.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Stream(params byte[][] parts) => JpegXtRawSegments.Join([.. JpegXtRawSegments.StartOfImage, .. JpegXtRawSegments.Join(parts)]);

    /// <summary>Builds a base image with one legacy HDR application segment.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="payload">The segment payload.</param>
    /// <returns>The case.</returns>
    private static JpegXtCodestreamCase Legacy(string name, ReadOnlySpan<byte> payload)
    {
        var baseImage = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, CancellationToken.None);
        return new(name, JpegXtTestImages.Insert(baseImage, [JpegXtRawSegments.Segment(JpegXtRawSegments.Application11, payload)]));
    }
}
