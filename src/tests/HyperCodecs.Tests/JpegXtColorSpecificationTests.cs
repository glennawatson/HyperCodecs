// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Checks the colour merging specification of JPEG XT images.</summary>
public sealed class JpegXtColorSpecificationTests
{
    /// <summary>The Adobe transform code for RGB data.</summary>
    private const byte AdobeRedGreenBlue = 0;

    /// <summary>A precision other than eight bits.</summary>
    private const byte TwelveBits = 12;

    /// <summary>The YCbCr transform selector.</summary>
    private const byte LumaChromaSelector = 0x20;

    /// <summary>The identity transform selector.</summary>
    private const byte IdentitySelector = 0x10;

    /// <summary>The conversion that keeps eight-bit output.</summary>
    private static readonly byte[] IdentityConversion = JpegXtTestBoxes.Box("OCON", [0, 0, 0]);

    /// <summary>Supplies specifications that decode as ordinary RGBA8.</summary>
    /// <returns>The specifications.</returns>
    public static IEnumerable<Func<JpegXtSpecificationCase>> AcceptedSpecifications()
    {
        yield return static () => new("identity conversion", IdentityConversion);
        yield return static () => new("zero transform boxes", JpegXtTestBoxes.Join(JpegXtTestBoxes.Box("LDCT", [0]), JpegXtTestBoxes.Box("RSPC", [0])));
        yield return static () => new("empty", []);
        yield return static () => new("clamping conversion", JpegXtTestBoxes.Box("OCON", [0x02, 0, 0]));
    }

    /// <summary>Supplies specifications that cannot be decoded as ordinary RGBA8.</summary>
    /// <returns>The specifications.</returns>
    public static IEnumerable<Func<JpegXtSpecificationCase>> UnsupportedSpecifications()
    {
        yield return static () => new("repeated conversion", JpegXtTestBoxes.Join(IdentityConversion, IdentityConversion));
        yield return static () => new("unknown conversion", JpegXtTestBoxes.Box("OCON", [1, 0, 0]));
        yield return static () => new("conversion with a table index", JpegXtTestBoxes.Box("OCON", [0, 1, 0]));
        yield return static () => new("conversion with a final byte", JpegXtTestBoxes.Box("OCON", [0, 0, 1]));
        yield return static () => new("long colour transform on gray", JpegXtTestBoxes.Box("LTRF", [LumaChromaSelector, 0]));
        yield return static () => new("short conversion", JpegXtTestBoxes.Box("OCON", [0]));
        yield return static () => new("conversion between the half outputs", JpegXtTestBoxes.Box("OCON", [0x85, 0, 0]));
        yield return static () => new("half output", JpegXtTestBoxes.Box("OCON", [0x84, 0, 0]));
        yield return static () => new("clamped half output", JpegXtTestBoxes.Box("OCON", [0x86, 0, 0]));
        yield return static () => new("base point tables", JpegXtTestBoxes.Box("LPTS", [0, 0]));
        yield return static () => new("unknown box", JpegXtTestBoxes.Box("XXXX", [0]));
        yield return static () => new("nonzero discrete cosine transform", JpegXtTestBoxes.Box("LDCT", [1]));
        yield return static () => new("nonzero refinement", JpegXtTestBoxes.Box("RSPC", [1]));
        yield return static () => new("empty refinement", JpegXtTestBoxes.Box("RSPC", []));
        yield return static () => new("colour transform on gray", JpegXtTestBoxes.Box("LTRF", [LumaChromaSelector]));
    }

    /// <summary>Decodes specifications that keep eight-bit output.</summary>
    /// <param name="specification">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(AcceptedSpecifications))]
    public async Task Decode_AcceptedSpecification_ReturnsTheImage(JpegXtSpecificationCase specification, CancellationToken cancellationToken)
    {
        var source = Gray(specification.Specification, cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.Decode(source, output, cancellationToken);
        await Assert.That(size.Width).IsEqualTo(JpegXtTestImages.Side);
    }

    /// <summary>Rejects specifications that need another output format.</summary>
    /// <param name="specification">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedSpecifications))]
    public async Task Decode_UnsupportedSpecification_ThrowsNotSupported(JpegXtSpecificationCase specification, CancellationToken cancellationToken)
    {
        var source = Gray(specification.Specification, cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects repeated or malformed base point tables.</summary>
    /// <param name="payload">The table selector payload.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(new byte[] { 0 })]
    [Arguments(new byte[] { 0, 0, 0 })]
    public async Task Decode_MalformedBasePointTables_ThrowsInvalidData(byte[] payload, CancellationToken cancellationToken)
    {
        var source = Gray(JpegXtTestBoxes.Box("LPTS", payload), cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a repeated base point table box.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_RepeatedBasePointTables_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var tables = JpegXtTestBoxes.Box("LPTS", [0, 0]);
        var source = Gray(JpegXtTestBoxes.Join(tables, tables), cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects base images that are not eight-bit.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_TwelveBitBase_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var gray = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken);
        var source = JpegXtTestImages.Insert(JpegXtTestImages.WithExtendedPrecision(gray, TwelveBits), [JpegXtTestImages.Packet("SPEC"u8, IdentityConversion)]);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects base images that have four components.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_FourComponentBase_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = JpegXtTestImages.Insert(JpegXtTestImages.FourComponents(JpegXtTestImages.Side, cancellationToken), [JpegXtTestImages.Packet("SPEC"u8, IdentityConversion)]);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Accepts an explicit YCbCr transform for a luma and chroma image.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_LumaChromaTransformOnLumaChromaImage_ReturnsTheImage(CancellationToken cancellationToken)
    {
        var source = Colour(null, LumaChromaSelector, cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.Decode(source, output, cancellationToken);
        await Assert.That(size.Width).IsEqualTo(JpegXtTestImages.Side);
    }

    /// <summary>Accepts an explicit identity transform for an RGB image.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_IdentityTransformOnRedGreenBlueImage_ReturnsTheImage(CancellationToken cancellationToken)
    {
        var source = Colour(JpegXtTestImages.Adobe(AdobeRedGreenBlue), IdentitySelector, cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.Decode(source, output, cancellationToken);
        await Assert.That(size.Width).IsEqualTo(JpegXtTestImages.Side);
    }

    /// <summary>Rejects a transform that does not match the image colour.</summary>
    /// <param name="adobe">Whether the image is marked as RGB.</param>
    /// <param name="selector">The transform selector.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false, IdentitySelector)]
    [Arguments(true, LumaChromaSelector)]
    public async Task Decode_MismatchedTransform_ThrowsNotSupported(bool adobe, byte selector, CancellationToken cancellationToken)
    {
        var source = Colour(adobe ? JpegXtTestImages.Adobe(AdobeRedGreenBlue) : null, selector, cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Builds a grayscale image with a specification box.</summary>
    /// <param name="specification">The specification payload.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Gray(byte[] specification, CancellationToken cancellationToken) =>
        JpegXtTestImages.Insert(JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken), [JpegXtTestImages.Packet("SPEC"u8, specification)]);

    /// <summary>Builds a three-component image with an explicit base transform.</summary>
    /// <param name="adobe">An optional Adobe marker.</param>
    /// <param name="selector">The transform selector.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Colour(byte[]? adobe, byte selector, CancellationToken cancellationToken)
    {
        var size = new ImageSize(JpegXtTestImages.Side, JpegXtTestImages.Side);
        var writer = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(new byte[size.RedGreenBlueAlphaByteCount], size, writer, cancellationToken);
        var specification = JpegXtTestImages.Packet("SPEC"u8, JpegXtTestBoxes.Box("LTRF", [selector]));
        return JpegXtTestImages.Insert(writer.WrittenSpan.ToArray(), adobe is null ? [specification] : [adobe, specification]);
    }
}
