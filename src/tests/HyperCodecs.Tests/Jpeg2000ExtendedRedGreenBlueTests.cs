// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies the JPX Baseline e-sRGB and ROMM RGB declarations and raster conversion.</summary>
public sealed class Jpeg2000ExtendedRedGreenBlueTests
{
    /// <summary>The e-sRGB black code at a 10-bit precision.</summary>
    private const int ExtendedBlack = 384;

    /// <summary>The e-sRGB white code at a 10-bit precision.</summary>
    private const int ExtendedWhite = 894;

    /// <summary>The lowest e-sRGB precision defined in PIMA 7667.</summary>
    private const int ExtendedDepth = 10;

    /// <summary>The 12-bit precision common to both colour encodings.</summary>
    private const int TwelveBits = 12;

    /// <summary>The T.801 reader requirement for e-sRGB.</summary>
    private const ushort ExtendedFeature = 60;

    /// <summary>The T.801 reader requirement for ROMM RGB.</summary>
    private const ushort RommFeature = 61;

    /// <summary>Converts both e-sRGB endpoints and colours outside the sRGB display gamut.</summary>
    /// <param name="depth">The PIMA 7667 code precision.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The complete channel and metadata verification.</returns>
    [Test]
    [Arguments(ExtendedDepth)]
    [Arguments(TwelveBits)]
    [Arguments(Jpeg2000SamplePrecision.WordBits)]
    public async Task Decode_ExtendedSrgb_ClipsWithoutLosingTheOffset(int depth, CancellationToken token)
    {
        const int MidCode = 640;
        const int DisplayMiddle = 128;
        var shift = depth - ExtendedDepth;
        var maximum = (1 << depth) - 1;
        ReadOnlySpan<int> native = [ExtendedBlack << shift, (ExtendedBlack - 1) << shift, MidCode << shift, ExtendedWhite << shift, maximum, maximum];
        var file = Encode(native, new(depth, false), Jpeg2000ColorSpace.ExtendedSrgb, Jpeg2000AlphaAssociation.None, token);
        await Assert.That(MatchesNative(file, native, token)).IsTrue();
        var display = ImageDecoders.Load(file, token);
        ReadOnlySpan<byte> expected = [0, DisplayMiddle, byte.MaxValue, byte.MaxValue, 0, byte.MaxValue, byte.MaxValue, byte.MaxValue];
        await Assert.That(display.Pixels.Span.SequenceEqual(expected)).IsTrue();
        await Assert.That(HasDeclaration(file, Jpeg2000ColorSpace.ExtendedSrgb, ExtendedFeature, token)).IsTrue();
    }

    /// <summary>Inverts ROMM RGB's linear toe and power curve for neutral samples across its standard precisions.</summary>
    /// <param name="depth">The ISO 22028-2 code precision.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The complete channel and metadata verification.</returns>
    [Test]
    [Arguments(Jpeg2000SamplePrecision.ByteBits)]
    [Arguments(TwelveBits)]
    [Arguments(Jpeg2000SamplePrecision.WordBits)]
    public async Task Decode_RommRedGreenBlue_UsesTheToeAndProjectsD50White(int depth, CancellationToken token)
    {
        const int ToeShift = 6;
        const byte ToeDisplay = 3;
        const byte MiddleDisplay = 146;
        var maximum = (1 << depth) - 1;
        ReadOnlySpan<int> gray = [0, (maximum >> ToeShift) + 1, (maximum >> 1) + 1, maximum];
        ReadOnlySpan<int> samples = [.. gray, .. gray, .. gray];
        var file = Encode(samples, new(depth, false), Jpeg2000ColorSpace.RommRedGreenBlue, Jpeg2000AlphaAssociation.None, token);
        await Assert.That(MatchesNative(file, samples, token)).IsTrue();
        var display = ImageDecoders.Load(file, token);
        ReadOnlySpan<byte> expected = [
            0, 0, 0, byte.MaxValue,
            ToeDisplay, ToeDisplay, ToeDisplay, byte.MaxValue,
            MiddleDisplay, MiddleDisplay, MiddleDisplay, byte.MaxValue,
            byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue,
        ];
        await Assert.That(display.Pixels.Span.SequenceEqual(expected)).IsTrue();
        await Assert.That(HasDeclaration(file, Jpeg2000ColorSpace.RommRedGreenBlue, RommFeature, token)).IsTrue();
    }

    /// <summary>Restores straight e-sRGB codes before removing the offset from partially covered pixels.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The complete alpha and colour verification.</returns>
    [Test]
    public async Task Decode_ExtendedSrgbWithAssociatedOpacity_UnassociatesBeforeOffset(CancellationToken token)
    {
        const int AssociatedRed = 192;
        const int AssociatedGreen = 320;
        const int AssociatedBlue = 447;
        const int HalfAlpha = 512;
        const byte DisplayMiddle = 128;
        ReadOnlySpan<int> samples = [AssociatedRed, 0, AssociatedGreen, 0, AssociatedBlue, 0, HalfAlpha, 0];
        var file = Encode(samples, new(ExtendedDepth, false), Jpeg2000ColorSpace.ExtendedSrgb, Jpeg2000AlphaAssociation.Premultiplied, token);
        var display = ImageDecoders.Load(file, token);
        ReadOnlySpan<byte> expected = [0, DisplayMiddle, byte.MaxValue, DisplayMiddle, 0, 0, 0, 0];
        await Assert.That(display.Pixels.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Copies straight opacity without changing the underlying e-sRGB colour bytes.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact colour and alpha comparison.</returns>
    [Test]
    public async Task Decode_ExtendedSrgbWithStraightOpacity_PreservesColor(CancellationToken token)
    {
        const int MidCode = 640;
        const int HalfAlpha = 512;
        const byte DisplayMiddle = 128;
        ReadOnlySpan<int> samples = [ExtendedBlack, ExtendedWhite, MidCode, ExtendedBlack, ExtendedWhite, ExtendedBlack, HalfAlpha, 0];
        var file = Encode(samples, new(ExtendedDepth, false), Jpeg2000ColorSpace.ExtendedSrgb, Jpeg2000AlphaAssociation.Straight, token);
        var display = ImageDecoders.Load(file, token);
        ReadOnlySpan<byte> expected = [0, DisplayMiddle, byte.MaxValue, DisplayMiddle, byte.MaxValue, 0, 0, 0];
        await Assert.That(display.Pixels.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Interprets zero in signed JPX as black instead of applying the unsigned code offset.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The complete display and native-code comparisons.</returns>
    [Test]
    public async Task Decode_SignedExtendedSrgb_UsesZeroForBlack(CancellationToken token)
    {
        const int Negative = -512;
        const int Positive = 512;
        const int Maximum = (1 << (TwelveBits - 1)) - 1;
        const byte ExpectedGreen = 80;
        ReadOnlySpan<int> samples = [Negative, 0, Positive, 0, Maximum, 0];
        var file = Encode(samples, new(TwelveBits, true), Jpeg2000ColorSpace.ExtendedSrgb, Jpeg2000AlphaAssociation.None, token);
        await Assert.That(MatchesNative(file, samples, token)).IsTrue();
        var display = ImageDecoders.Load(file, token);
        ReadOnlySpan<byte> expected = [0, ExpectedGreen, byte.MaxValue, byte.MaxValue, 0, 0, 0, byte.MaxValue];
        await Assert.That(display.Pixels.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rounds wide device samples on either side of an eight-bit display threshold.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The comparison against the exact display bytes.</returns>
    [Test]
    public async Task Decode_WideExtendedSrgb_DoesNotNarrowBeforeConversion(CancellationToken token)
    {
        const int Depth = Jpeg2000SamplePrecision.MaximumDeclaredBits;
        const int CodeShift = Depth - ExtendedDepth + 1;
        const long Black = (1L << (Depth - 2)) + (1L << (Depth - 3));
        const long HalfIntensity = Black + (1L << (CodeShift - 1));
        var size = new ImageSize(1, 1);
        var precision = new Jpeg2000SamplePrecision(Depth, false);
        ReadOnlySpan<Jpeg2000ComponentPlane> planes = [
            new(size, 0, 0, 0, 1, 1, precision),
            new(size, 1, 0, 0, 1, 1, precision),
            new(size, Jpeg2000Header.ColorComponents - 1, 0, 0, 1, 1, precision),
        ];
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeWidePlanarJpx(
            [HalfIntensity - 1, HalfIntensity, HalfIntensity + 1],
            size,
            planes,
            Jpeg2000EncodingOptions.Default,
            new(Jpeg2000ColorSpace.ExtendedSrgb, default, default),
            writer,
            token);
        var result = ImageDecoders.Load(writer.WrittenMemory, token);
        ReadOnlySpan<byte> expected = [0, 1, 1, byte.MaxValue];
        await Assert.That(result.Pixels.Span.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Produces a lossless JPX with the supplied planar code values.</summary>
    /// <param name="samples">The native codes in component order.</param>
    /// <param name="precision">The shared component precision and signedness.</param>
    /// <param name="space">The registered JPX colour space.</param>
    /// <param name="opacity">Whether an extra alpha component is present.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The JPX file.</returns>
    private static byte[] Encode(
        ReadOnlySpan<int> samples,
        Jpeg2000SamplePrecision precision,
        Jpeg2000ColorSpace space,
        Jpeg2000AlphaAssociation opacity,
        CancellationToken token)
    {
        var channels = opacity == Jpeg2000AlphaAssociation.None ? Jpeg2000Header.ColorComponents : ImageSize.PixelBytes;
        var size = new ImageSize(samples.Length / channels, 1);
        Span<Jpeg2000ComponentPlane> storage = stackalloc Jpeg2000ComponentPlane[ImageSize.PixelBytes];
        var planes = storage[..channels];
        for (var index = 0; index < planes.Length; index++)
        {
            planes[index] = new(size, index * size.Width, 0, 0, 1, 1, precision);
        }

        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarJpx(samples, size, planes, Jpeg2000EncodingOptions.Default, new(space, opacity, default), writer, token);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Checks the Baseline brand, the reader feature and the enumerated COLR method.</summary>
    /// <param name="source">The generated JPX file.</param>
    /// <param name="space">The expected registered colour space.</param>
    /// <param name="feature">The T.801 reader requirements feature.</param>
    /// <param name="token">Cancels reading the file.</param>
    /// <returns>Whether all three fields advertise the selected colour space.</returns>
    private static bool HasDeclaration(ReadOnlySpan<byte> source, Jpeg2000ColorSpace space, ushort feature, CancellationToken token)
    {
        const int TrailingFeatureBytes = sizeof(ushort) + 1 + sizeof(ushort);
        var boxes = source[Jpeg2000Image.Jp2Signature.Length..];
        var fileType = Jp2Boxes.ReadBox(ref boxes, out _);
        var requirements = Jp2Boxes.ReadBox(ref boxes, out _);
        var colors = Jpeg2000Decoder.GetFileMetadata(source, token).GetColorSpecifications(token);
        return fileType.EndsWith("jpxb"u8)
            && BinaryPrimitives.ReadUInt16BigEndian(requirements[(requirements.Length - TrailingFeatureBytes)..]) == feature
            && colors.MoveNext()
            && colors.Current.EnumeratedColorSpace == (uint)space;
    }

    /// <summary>Checks that the encoder preserves the original device codes.</summary>
    /// <param name="source">The generated JPX file.</param>
    /// <param name="native">The original planar codes.</param>
    /// <param name="token">Cancels native decoding.</param>
    /// <returns>Whether the native codes round-trip exactly.</returns>
    private static bool MatchesNative(ReadOnlySpan<byte> source, ReadOnlySpan<int> native, CancellationToken token)
    {
        var decoded = new int[native.Length];
        _ = Jpeg2000Decoder.DecodePlanar(source, decoded, token);
        return native.SequenceEqual(decoded);
    }
}
