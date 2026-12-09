// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;
using HyperCodecs.Mjpeg;

namespace HyperCodecs.Tests;

/// <summary>Tests how the Motion JPEG writer indexes the segments of a source JPEG.</summary>
public sealed class MotionJpegSourceFieldsTests
{
    /// <summary>The width and height of the test picture.</summary>
    private const int Side = 16;

    /// <summary>The quality of the test picture.</summary>
    private const int Quality = 90;

    /// <summary>The colour planes of the picture.</summary>
    private const int Planes = 3;

    /// <summary>The quantisation tables of the picture.</summary>
    private const int Tables = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bytes of one 8 bit quantisation table with its selector byte.</summary>
    private const int TableBytes = 65;

    /// <summary>The bytes of a marker and its length word.</summary>
    private const int MarkerAndLength = 4;

    /// <summary>The length word of a segment that holds one table.</summary>
    private const byte OneTableLength = TableBytes + LengthWord;

    /// <summary>The bytes of a length word.</summary>
    private const int LengthWord = 2;

    /// <summary>The position of the length word after a marker.</summary>
    private const int LengthAt = 2;

    /// <summary>The second byte of the first restart marker.</summary>
    private const byte FirstRestart = 0xD0;

    /// <summary>The second byte of a quantisation table marker.</summary>
    private const byte QuantisationMarker = 0xDB;

    /// <summary>Checks that a restart marker inside the scan is kept in a Motion JPEG A field and refused in a B field.</summary>
    /// <param name="markerless">Whether restart markers are disallowed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Read_RestartMarkerInTheScan_IsKeptOnlyWhenMarkersAreAllowed(bool markerless)
    {
        var pixels = new byte[Side * Side * Planes];
        new SeededRandom(Side).NextBytes(pixels);
        var output = new System.Buffers.ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24(pixels, new(Side, Side), Quality, JpegChromaSubsampling.Yuv420, output, CancellationToken.None);
        var jpeg = output.WrittenSpan.ToArray();
        var end = jpeg.Length - LengthWord;
        byte[] source = [.. jpeg[..end], byte.MaxValue, FirstRestart, .. jpeg[end..]];
        if (markerless)
        {
            await Assert.That(() => MotionJpegSourceFields.Read(source, markerless, CancellationToken.None)).Throws<InvalidDataException>();
            return;
        }

        var field = MotionJpegSourceFields.Read(source, markerless, CancellationToken.None);
        await Assert.That(field.Entropy.End.Value).IsEqualTo(end + LengthWord);
    }

    /// <summary>Checks that quantisation tables in separate segments are counted together.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TablesInSeparateSegments_AddsTheirPayloads()
    {
        var pixels = new byte[Side * Side * Planes];
        new SeededRandom(Side).NextBytes(pixels);
        var output = new System.Buffers.ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24(pixels, new(Side, Side), Quality, JpegChromaSubsampling.Yuv420, output, CancellationToken.None);
        var source = output.WrittenSpan;
        var start = source.IndexOf((ReadOnlySpan<byte>)[byte.MaxValue, QuantisationMarker]);
        var together = source[start..];
        var length = (together[LengthAt] << ByteBits) | together[LengthAt + 1];
        var split = new List<byte>(source[..start].ToArray());
        for (var table = 0; table < Tables; table++)
        {
            split.AddRange([byte.MaxValue, QuantisationMarker, 0, OneTableLength]);
            split.AddRange(together.Slice(MarkerAndLength + (table * TableBytes), TableBytes).ToArray());
        }

        split.AddRange(together[(length + LengthWord)..].ToArray());
        var field = MotionJpegSourceFields.Read(split.ToArray(), false, CancellationToken.None);
        await Assert.That(field.QuantisationBytes).IsEqualTo(TableBytes * Tables);
    }
}
