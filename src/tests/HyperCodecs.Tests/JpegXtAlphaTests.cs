// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG XT base alpha specifications, alpha codestreams and composition modes.</summary>
public sealed class JpegXtAlphaTests
{
    /// <summary>The composition mode that ignores the alpha layer.</summary>
    private const int Opaque = 0;

    /// <summary>The composition mode with straight alpha.</summary>
    private const int Straight = 1;

    /// <summary>The composition mode with premultiplied alpha.</summary>
    private const int Premultiplied = 2;

    /// <summary>A composition mode outside the specification.</summary>
    private const int UnknownMode = 4;

    /// <summary>The composition mode that removes a matte.</summary>
    private const int MatteRemoval = 3;

    /// <summary>The average coefficient that gives full opacity.</summary>
    private const int FullOpacityAverage = 1016;

    /// <summary>The average coefficient that gives zero opacity.</summary>
    private const int ZeroOpacityAverage = -1023;

    /// <summary>A matte component larger than a byte.</summary>
    private const ushort WideMatte = 256;

    /// <summary>The table index used for the alpha component.</summary>
    private const int AlphaIndex = 1;

    /// <summary>The table index byte of the alpha component.</summary>
    private const byte AlphaIndexByte = 0x10;

    /// <summary>The conversion that clamps after a lookup.</summary>
    private const byte ClampedLookup = 0x03;

    /// <summary>The conversion that clamps without a lookup.</summary>
    private const byte ClampedIdentity = 0x02;

    /// <summary>A conversion kind outside the specification.</summary>
    private const byte UnknownConversion = 0x04;

    /// <summary>A precision that the baseline JPEG decoder accepts but alpha does not.</summary>
    private const byte TwelveBits = 12;

    /// <summary>The offset of the second curve parameter in the curve box.</summary>
    private const int SecondParameterOffset = 6;

    /// <summary>The offset of the first curve parameter in the curve box.</summary>
    private const int FirstParameterOffset = 2;

    /// <summary>The composition in straight alpha mode.</summary>
    private static readonly byte[] StraightComposition = JpegXtTestBoxes.Composition(Straight, 0, 0, 0);

    /// <summary>Supplies specifications that are valid and decode with the default opacity.</summary>
    /// <returns>The specifications.</returns>
    public static IEnumerable<Func<JpegXtSpecificationCase>> AcceptedSpecifications()
    {
        yield return static () => new("lookup conversion", Specification(Curve(JpegXtTestBoxes.StandardCurve(0)), Conversion(1, 0)));
        yield return static () => new("clamped lookup conversion", Specification(Curve(JpegXtTestBoxes.StandardCurve(AlphaIndex)), Conversion(ClampedLookup, AlphaIndexByte)));
        yield return static () => new("identity conversion", Specification(Conversion(0, 0)));
        yield return static () => new("clamping conversion", Specification(Conversion(ClampedIdentity, 0)));
        yield return static () => new("zero transforms", Specification(JpegXtTestBoxes.Box("LDCT", [0x00]), JpegXtTestBoxes.Box("RSPC", [0x00])));
    }

    /// <summary>Supplies specifications the decoder does not support.</summary>
    /// <returns>The specifications.</returns>
    public static IEnumerable<Func<JpegXtSpecificationCase>> UnsupportedSpecifications()
    {
        yield return static () => new("second composition", Specification(StraightComposition));
        yield return static () => new("empty curve", Specification(Curve([])));
        yield return static () => new("empty conversion", Specification(JpegXtTestBoxes.Box("OCON", [])));
        yield return static () => new("second curve", Specification(Curve(JpegXtTestBoxes.StandardCurve(0)), Curve(JpegXtTestBoxes.StandardCurve(0))));
        yield return static () => new("second conversion", Specification(Conversion(0, 0), Conversion(0, 0)));
        yield return static () => new("unknown subbox", Specification(JpegXtTestBoxes.Box("XXXX", [0x01])));
        yield return static () => new("nonzero base transform", Specification(JpegXtTestBoxes.Box("LDCT", [0x01])));
        yield return static () => new("nonzero refinement", Specification(JpegXtTestBoxes.Box("RSPC", [0x01])));
        yield return static () => new("conversion of the wrong length", Specification(Curve(JpegXtTestBoxes.StandardCurve(0)), JpegXtTestBoxes.Box("OCON", [0x01, 0x00])));
        yield return static () => new("unknown conversion kind", Specification(Curve(JpegXtTestBoxes.StandardCurve(0)), Conversion(UnknownConversion, 0)));
        yield return static () => new("clamping conversion with a table index", Specification(Conversion(ClampedIdentity, 0, 1)));
        yield return static () => new("lookup without a curve", Specification(Conversion(1, 0)));
        yield return static () => new("identity with a table index", Specification(Conversion(0, 1)));
        yield return static () => new("curve of the wrong length", Specification(Curve(Truncated()), Conversion(1, 0)));
        yield return static () => new("curve of another type", Specification(Curve(Altered(0, 0x04)), Conversion(1, 0)));
        yield return static () => new("curve for another table", Specification(Curve(JpegXtTestBoxes.StandardCurve(AlphaIndex)), Conversion(1, 0)));
        yield return static () => new("curve without rounding", Specification(Curve(Altered(1, 0x00)), Conversion(1, 0)));
        yield return static () => new("curve with a lower end point", Specification(Curve(Altered(FirstParameterOffset, 0x3F)), Conversion(1, 0)));
        yield return static () => new("curve with an upper end point", Specification(Curve(Altered(SecondParameterOffset, 0x3F)), Conversion(1, 0)));
    }

    /// <summary>Keeps the base image opaque when the composition mode says so.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_OpaqueComposition_LeavesTheBaseOpaque(CancellationToken cancellationToken)
    {
        var pixels = Decode(Build(JpegXtTestBoxes.Composition(Opaque, 0, 0, 0), Alpha(JpegXtTestImages.DarkAverage, cancellationToken)), cancellationToken);
        await Assert.That(HasAlpha(pixels, byte.MaxValue)).IsTrue();
    }

    /// <summary>Applies the default opacity with a specification that is valid.</summary>
    /// <param name="specification">The specification case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(AcceptedSpecifications))]
    public async Task Decode_AcceptedSpecification_AppliesTheOpacity(JpegXtSpecificationCase specification, CancellationToken cancellationToken)
    {
        var pixels = Decode(Build(specification.Specification, Alpha(JpegXtTestImages.DarkAverage, cancellationToken)), cancellationToken);
        await Assert.That(HasAlpha(pixels, JpegXtTestImages.Opacity)).IsTrue();
    }

    /// <summary>Rejects specifications the decoder cannot apply.</summary>
    /// <param name="specification">The specification case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedSpecifications))]
    public async Task Decode_UnsupportedSpecification_ThrowsNotSupported(JpegXtSpecificationCase specification, CancellationToken cancellationToken)
    {
        var source = Build(specification.Specification, Alpha(JpegXtTestImages.DarkAverage, cancellationToken));
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects an alpha composition method outside the specification.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_UnknownCompositionMethod_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Build(JpegXtTestBoxes.Composition(UnknownMode, 0, 0, 0), Alpha(JpegXtTestImages.DarkAverage, cancellationToken));
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Applies base alpha when the file type declares it.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_BaseAlphaBrand_AppliesTheOpacity(CancellationToken cancellationToken)
    {
        var alpha = Build(StraightComposition, Alpha(JpegXtTestImages.DarkAverage, cancellationToken));
        var source = JpegXtTestImages.Insert(alpha, [JpegXtTestImages.Packet("ftyp"u8, "jpxt\0\0\0\0acbp"u8)]);
        await Assert.That(HasAlpha(Decode(source, cancellationToken), JpegXtTestImages.Opacity)).IsTrue();
    }

    /// <summary>Rejects a matte that does not fit in the eight-bit base.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_MatteBeyondEightBits_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Build(JpegXtTestBoxes.Composition(MatteRemoval, WideMatte, 0, 0), Alpha(JpegXtTestImages.DarkAverage, cancellationToken));
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Restores the straight colour from premultiplied samples, including opaque and transparent pixels.</summary>
    /// <param name="average">The alpha average coefficient.</param>
    /// <param name="alpha">The expected opacity.</param>
    /// <param name="color">The expected colour component.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(FullOpacityAverage, byte.MaxValue, 128)]
    [Arguments(ZeroOpacityAverage, 0, 0)]
    [Arguments(JpegXtTestImages.DarkAverage, 64, byte.MaxValue)]
    public async Task Decode_PremultipliedAlpha_RestoresTheStraightColour(int average, byte alpha, byte color, CancellationToken cancellationToken)
    {
        var pixels = Decode(Build(JpegXtTestBoxes.Composition(Premultiplied, 0, 0, 0), Alpha(average, cancellationToken)), cancellationToken);
        await Assert.That(HasAlpha(pixels, alpha)).IsTrue();
        await Assert.That(pixels[0]).IsEqualTo(color);
    }

    /// <summary>Skips opaque pixels when a matte is removed.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_MatteRemovalOfOpaquePixels_KeepsTheColour(CancellationToken cancellationToken)
    {
        var pixels = Decode(Build(JpegXtTestBoxes.Composition(MatteRemoval, 1, 1, 1), Alpha(FullOpacityAverage, cancellationToken)), cancellationToken);
        await Assert.That(HasAlpha(pixels, byte.MaxValue)).IsTrue();
        await Assert.That(pixels[0]).IsEqualTo(JpegXtTestImages.Gray);
    }

    /// <summary>Rejects an alpha layer that is not a JPEG.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_AlphaThatIsNotJpeg_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = Build(StraightComposition, "NOTJPEG"u8.ToArray());
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a specification with no alpha layer.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_SpecificationWithoutAlphaLayer_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var baseImage = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken);
        var source = JpegXtTestImages.Insert(baseImage, [JpegXtTestImages.Packet("ASPC"u8, StraightComposition)]);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an alpha layer with more than one component.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_ColourAlphaLayer_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var size = new ImageSize(JpegXtTestImages.Side, JpegXtTestImages.Side);
        var writer = new System.Buffers.ArrayBufferWriter<byte>();
        Images.Jpeg.JpegEncoder.Encode(new byte[size.RedGreenBlueAlphaByteCount], size, writer, cancellationToken);
        var source = Build(StraightComposition, writer.WrittenSpan.ToArray());
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an alpha layer that has extensions of its own.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_AlphaWithExtensions_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var inner = JpegXtTestImages.Insert(Alpha(JpegXtTestImages.DarkAverage, cancellationToken), [JpegXtTestImages.Packet("RESI"u8, [1])]);
        var source = Build(StraightComposition, inner);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects an alpha layer with more than eight bits per sample.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_TwelveBitAlphaLayer_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var alpha = Alpha(JpegXtTestImages.DarkAverage, cancellationToken);
        var source = Build(StraightComposition, JpegXtTestImages.WithExtendedPrecision(alpha, TwelveBits));
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Joins boxes after the straight composition into one specification payload.</summary>
    /// <param name="boxes">The boxes that follow the composition.</param>
    /// <returns>The payload.</returns>
    private static byte[] Specification(params byte[][] boxes) => JpegXtTestBoxes.Join([StraightComposition, .. boxes]);

    /// <summary>Wraps curve content in a CURV box.</summary>
    /// <param name="content">The curve content.</param>
    /// <returns>The box.</returns>
    private static byte[] Curve(byte[] content) => JpegXtTestBoxes.Box("CURV", content);

    /// <summary>Writes an OCON box.</summary>
    /// <param name="kind">The conversion kind.</param>
    /// <param name="index">The table index byte.</param>
    /// <returns>The box.</returns>
    private static byte[] Conversion(byte kind, byte index) => Conversion(kind, index, 0);

    /// <summary>Writes an OCON box with an explicit final byte.</summary>
    /// <param name="kind">The conversion kind.</param>
    /// <param name="index">The table index byte.</param>
    /// <param name="last">The final byte.</param>
    /// <returns>The box.</returns>
    private static byte[] Conversion(byte kind, byte index, byte last) => JpegXtTestBoxes.Box("OCON", [kind, index, last]);

    /// <summary>Drops the first byte of a standard curve.</summary>
    /// <returns>The shortened curve.</returns>
    private static byte[] Truncated() => JpegXtTestBoxes.StandardCurve(0).AsSpan(1).ToArray();

    /// <summary>Changes one byte of a standard curve.</summary>
    /// <param name="offset">The byte offset.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The altered curve.</returns>
    private static byte[] Altered(int offset, byte value)
    {
        var curve = JpegXtTestBoxes.StandardCurve(0);
        curve[offset] = value;
        return curve;
    }

    /// <summary>Creates a grayscale alpha layer.</summary>
    /// <param name="average">The average coefficient.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The alpha JPEG.</returns>
    private static byte[] Alpha(int average, CancellationToken cancellationToken) => JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, average, cancellationToken);

    /// <summary>Builds a base image with an alpha specification and an alpha layer.</summary>
    /// <param name="specification">The specification payload.</param>
    /// <param name="alpha">The alpha codestream.</param>
    /// <returns>The JPEG XT file.</returns>
    private static byte[] Build(byte[] specification, byte[] alpha)
    {
        var baseImage = JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, CancellationToken.None);
        return JpegXtTestImages.Insert(baseImage, [JpegXtTestImages.Packet("ASPC"u8, specification), JpegXtTestImages.Packet("ALFA"u8, alpha)]);
    }

    /// <summary>Decodes a JPEG XT file to packed pixels.</summary>
    /// <param name="source">The file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The pixels.</returns>
    private static byte[] Decode(byte[] source, CancellationToken cancellationToken)
    {
        var pixels = new byte[JpegXtTestImages.SampleCount];
        _ = JpegXtImages.Decode(source, pixels, cancellationToken);
        return pixels;
    }

    /// <summary>Checks the alpha byte of every pixel.</summary>
    /// <param name="pixels">The packed pixels.</param>
    /// <param name="alpha">The expected alpha.</param>
    /// <returns>Whether every pixel has the alpha.</returns>
    private static bool HasAlpha(byte[] pixels, byte alpha)
    {
        const int AlphaOffset = 3;
        for (var offset = AlphaOffset; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            if (pixels[offset] != alpha)
            {
                return false;
            }
        }

        return true;
    }
}
