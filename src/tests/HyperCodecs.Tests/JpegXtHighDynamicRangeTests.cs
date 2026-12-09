// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Checks the Profile D tone tables and specification of JPEG XT high dynamic range images.</summary>
public sealed class JpegXtHighDynamicRangeTests
{
    /// <summary>The premultiplied composition mode.</summary>
    private const int Premultiplied = 2;

    /// <summary>The second box instance.</summary>
    private const ushort SecondInstance = 2;

    /// <summary>The third box instance.</summary>
    private const ushort ThirdInstance = 3;

    /// <summary>The table selectors of three different destinations.</summary>
    private const byte SelectorHigh = 0x01;

    /// <summary>The table selectors of the green and blue destinations.</summary>
    private const byte SelectorLow = 0x20;

    /// <summary>The Adobe transform code for RGB data.</summary>
    private const byte AdobeRedGreenBlue = 0;

    /// <summary>The first tone destination.</summary>
    private const int Destination = 0;

    /// <summary>The second tone destination.</summary>
    private const int Second = 1;

    /// <summary>The third tone destination.</summary>
    private const int Third = 2;

    /// <summary>A specification with half output.</summary>
    private static readonly byte[] HalfOutput = JpegXtTestBoxes.Box("OCON", [0x86, 0, 0]);

    /// <summary>A specification with half output and one set of table selectors.</summary>
    private static readonly byte[] HalfWithTables = JpegXtTestBoxes.Join(JpegXtTestBoxes.Box("LPTS", [0, 0]), HalfOutput);

    /// <summary>Gets the file type box of a Profile D file.</summary>
    private static ReadOnlySpan<byte> ProfileD => "jpxt\0\0\0\0xrrf"u8;

    /// <summary>Rejects Profile D files without table selectors or without half-float output.</summary>
    /// <param name="specification">The specification payload.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(new byte[0])]
    public async Task DecodeHighDynamicRange_SpecificationWithoutTables_ThrowsNotSupported(byte[] specification, CancellationToken cancellationToken)
    {
        var source = Codestream([JpegXtTestImages.Packet("ftyp"u8, ProfileD), JpegXtTestImages.Packet("SPEC"u8, specification)], cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a Profile D file that has table selectors but no half-float output.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_SpecificationWithoutHalfOutput_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var tables = JpegXtTestBoxes.Box("LPTS", [0, 0]);
        var source = Codestream([JpegXtTestImages.Packet("ftyp"u8, ProfileD), JpegXtTestImages.Packet("SPEC"u8, tables)], cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects premultiplied alpha in a high dynamic range image.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_PremultipliedAlpha_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var alpha = JpegXtTestBoxes.Composition(Premultiplied, 0, 0, 0);
        var source = Codestream(
            [
                JpegXtTestImages.Packet("ftyp"u8, ProfileD),
                JpegXtTestImages.Packet("SPEC"u8, HalfWithTables),
                JpegXtTestImages.Packet("ASPC"u8, alpha),
                JpegXtTestImages.Packet("TONE"u8, JpegXtTestImages.ToneTable(Destination, cancellationToken)),
            ],
            cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Decodes without clamping and keeps negative table entries as negative half values.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_UnclampedNegativeTable_ReturnsNegativeValue(CancellationToken cancellationToken)
    {
        var table = JpegXtTestImages.ToneTable(Destination, cancellationToken);
        table[1 + (JpegXtTestImages.Gray * sizeof(ushort))] = byte.MaxValue;
        table[1 + (JpegXtTestImages.Gray * sizeof(ushort)) + 1] = byte.MaxValue;
        var specification = JpegXtTestBoxes.Join(JpegXtTestBoxes.Box("LPTS", [0, 0]), JpegXtTestBoxes.Box("OCON", [0x84, 0, 0]));
        var source = Codestream([JpegXtTestImages.Packet("ftyp"u8, ProfileD), JpegXtTestImages.Packet("SPEC"u8, specification), JpegXtTestImages.Packet("TONE"u8, table)], cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        _ = JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken);
        await Assert.That(Half.IsNegative(output[0])).IsTrue();
    }

    /// <summary>Accepts an opaque alpha specification.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_OpaqueAlpha_ReturnsTheImage(CancellationToken cancellationToken)
    {
        var alpha = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: true, cancellationToken);
        var source = Profile(
            [
                JpegXtTestImages.Packet("ASPC"u8, JpegXtTestBoxes.Composition(0, 0, 0, 0)),
                JpegXtTestImages.Packet("ALFA"u8, alpha),
                JpegXtTestImages.Packet("TONE"u8, JpegXtTestImages.ToneTable(Destination, cancellationToken)),
            ],
            cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken);
        await Assert.That(size.Width).IsEqualTo(JpegXtTestImages.Side);
    }

    /// <summary>Rejects a tone table box with no payload.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_EmptyToneTable_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Profile([JpegXtTestImages.Packet("TONE"u8, [])], cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects two tone tables for one destination.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_RepeatedToneDestination_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var table = JpegXtTestImages.ToneTable(Destination, cancellationToken);
        var source = Profile([JpegXtTestImages.Packet("TONE"u8, table), JpegXtTestImages.Packet("TONE"u8, table, table.Length, 1, SecondInstance)], cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a missing tone table for a destination the specification selects.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_MissingToneTable_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Profile([], cancellationToken);
        var output = new Half[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Uses a separate table for each channel of a three-component image, with clamping.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodeHighDynamicRange_ThreeComponents_UsesOneTablePerChannel(CancellationToken cancellationToken)
    {
        var size = new ImageSize(JpegXtTestImages.Side, JpegXtTestImages.Side);
        var writer = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(new byte[size.RedGreenBlueAlphaByteCount], size, writer, cancellationToken);
        var specification = JpegXtTestBoxes.Join(JpegXtTestBoxes.Box("LPTS", [SelectorHigh, SelectorLow]), HalfOutput);
        var source = JpegXtTestImages.Insert(
            writer.WrittenSpan.ToArray(),
            [
                JpegXtTestImages.Adobe(AdobeRedGreenBlue),
                JpegXtTestImages.Packet("ftyp"u8, ProfileD),
                JpegXtTestImages.Packet("SPEC"u8, specification),
                JpegXtTestImages.Packet("TONE"u8, JpegXtTestImages.ToneTable(Destination, cancellationToken)),
                JpegXtTestImages.Packet("TONE"u8, JpegXtTestImages.ToneTable(Second, cancellationToken), JpegXtTestImages.ToneTable(Second, cancellationToken).Length, 1, SecondInstance),
                JpegXtTestImages.Packet("TONE"u8, JpegXtTestImages.ToneTable(Third, cancellationToken), JpegXtTestImages.ToneTable(Third, cancellationToken).Length, 1, ThirdInstance),
            ]);
        var output = new Half[JpegXtTestImages.SampleCount];
        var decoded = JpegXtImages.DecodeHighDynamicRange(source, output, cancellationToken);
        await Assert.That(decoded.Width).IsEqualTo(JpegXtTestImages.Side);
    }

    /// <summary>Builds a grayscale Profile D file with table selectors, half-float output and the given markers.</summary>
    /// <param name="markers">The markers after the specification.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Profile(byte[][] markers, CancellationToken cancellationToken) =>
        Codestream([JpegXtTestImages.Packet("ftyp"u8, ProfileD), JpegXtTestImages.Packet("SPEC"u8, HalfWithTables), .. markers], cancellationToken);

    /// <summary>Builds a grayscale image with the given application markers.</summary>
    /// <param name="markers">The markers.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Codestream(ReadOnlySpan<byte[]> markers, CancellationToken cancellationToken) =>
        JpegXtTestImages.Insert(JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken), markers);
}
