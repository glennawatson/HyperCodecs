// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Checks the native PDF JPEG sample layout and colour transform rules.</summary>
public sealed class JpegPdfImagesTests
{
    /// <summary>The number of channels in RGB and YCbCr.</summary>
    private const int ColorChannels = 3;

    /// <summary>The byte offset of the transform after the start of the Adobe identifier.</summary>
    private const int AdobeTransformOffset = 11;

    /// <summary>The quality used to generate inputs for focused tests.</summary>
    private const int Quality = 96;

    /// <summary>The independently encoded baseline fixture.</summary>
    private const string BaselineFile = "image-baseline.jpg";

    /// <summary>The independently encoded progressive fixture.</summary>
    private const string ProgressiveFile = "image-progressive.jpg";

    /// <summary>The independently encoded 12-bit extended sequential fixture.</summary>
    private const string ExtendedFile = "image-extended-12.jpg";

    /// <summary>Compares the full-resolution planar samples with the regular decoder's packed RGB.</summary>
    /// <param name="name">The independently encoded JPEG fixture.</param>
    /// <param name="cancellationToken">Cancels fixture loading and decoding.</param>
    /// <returns>The size, layout and sample checks.</returns>
    [Test]
    [Arguments(BaselineFile)]
    [Arguments(ProgressiveFile)]
    public async Task Decode_PdfDefault_MatchesRedGreenBlueFromIndependentJpeg(string name, CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(name), cancellationToken);
        var information = JpegPdfImages.GetInformation(source, cancellationToken);
        var output = new byte[information.ByteCount + 1];
        output[^1] = byte.MaxValue;
        var expected = new byte[information.Size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, expected, cancellationToken);
        await Assert.That(JpegPdfImages.Decode(source, output, JpegPdfColorTransform.Automatic, cancellationToken)).IsEqualTo(information);
        await Assert.That(information.Components).IsEqualTo(ColorChannels);
        await Assert.That(MatchesRedGreenBlue(output, expected)).IsTrue();
        await Assert.That(output[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Checks that Adobe APP14 takes precedence over the explicit PDF dictionary entry.</summary>
    /// <param name="marker">The marker's transform code.</param>
    /// <param name="requested">The opposing PDF dictionary entry.</param>
    /// <param name="expected">The expected transform without a marker.</param>
    /// <param name="cancellationToken">Cancels fixture loading and decoding.</param>
    /// <returns>The sample comparison.</returns>
    [Test]
    [Arguments((byte)0, JpegPdfColorTransform.Convert, JpegPdfColorTransform.None)]
    [Arguments((byte)1, JpegPdfColorTransform.None, JpegPdfColorTransform.Convert)]
    public async Task Decode_AdobeTransform_OverridesDictionary(byte marker, JpegPdfColorTransform requested, JpegPdfColorTransform expected, CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(BaselineFile), cancellationToken);
        var information = JpegPdfImages.GetInformation(source, cancellationToken);
        var encoded = WithAdobeMarker(source, marker);
        var actual = new byte[information.ByteCount];
        var reference = new byte[actual.Length];
        var other = new byte[actual.Length];
        _ = JpegPdfImages.Decode(encoded, actual, requested, cancellationToken);
        _ = JpegPdfImages.Decode(source, reference, expected, cancellationToken);
        _ = JpegPdfImages.Decode(source, other, requested, cancellationToken);
        await Assert.That(actual.AsSpan().SequenceEqual(reference)).IsTrue();
        await Assert.That(actual.AsSpan().SequenceEqual(other)).IsFalse();
    }

    /// <summary>Checks that conversion leaves the black plane intact and complements only the three colour planes.</summary>
    /// <param name="cancellationToken">Cancels coding and reconstruction.</param>
    /// <returns>The comparison with the explicit no-marker PDF transform.</returns>
    [Test]
    public async Task Decode_AdobeLumaChromaBlack_PreservesBlackSamples(CancellationToken cancellationToken)
    {
        const int Width = 13;
        const int Height = 9;
        const int PlaneLength = Width * Height;
        var size = new ImageSize(Width, Height);
        var inks = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Width).NextBytes(inks);
        var writer = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeLumaChromaBlack(inks, size, Quality, JpegChromaSubsampling.Yuv444, writer, cancellationToken);
        var decoded = new byte[inks.Length];
        var noTransform = new byte[inks.Length];
        _ = JpegPdfImages.Decode(writer.WrittenSpan, decoded, JpegPdfColorTransform.None, cancellationToken);
        var unmarked = WithoutAdobeMarker(writer.WrittenSpan);
        _ = JpegPdfImages.Decode(unmarked, noTransform, JpegPdfColorTransform.Automatic, cancellationToken);
        await Assert.That(decoded.AsSpan(ColorChannels * PlaneLength).SequenceEqual(noTransform.AsSpan(ColorChannels * PlaneLength))).IsTrue();
        await Assert.That(MatchesConversion(noTransform, decoded, PlaneLength, cyanMagentaYellowBlack: true)).IsTrue();

        var explicitTransform = new byte[inks.Length];
        _ = JpegPdfImages.Decode(unmarked, explicitTransform, JpegPdfColorTransform.Convert, cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(explicitTransform)).IsTrue();
    }

    /// <summary>Checks that unmarked CMYK retains its original polarity rather than Adobe's inverted polarity.</summary>
    /// <param name="cancellationToken">Cancels coding and reconstruction.</param>
    /// <returns>The packed white pixel and raw zero components.</returns>
    [Test]
    public async Task Decode_UnmarkedCyanMagentaYellowBlack_LeavesPolarityToTheCaller(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeCyanMagentaYellowBlack32([0xFF, 0xFF, 0xFF, 0xFF], new(1, 1), Quality, output, cancellationToken);
        var unmarked = WithoutAdobeMarker(output.WrittenSpan);
        var planes = new byte[ImageSize.PixelBytes];
        var redGreenBlueAlpha = new byte[ImageSize.PixelBytes];
        _ = JpegPdfImages.Decode(unmarked, planes, JpegPdfColorTransform.Automatic, cancellationToken);
        _ = ImageDecoders.Decode(unmarked, redGreenBlueAlpha, cancellationToken);
        await Assert.That(Convert.ToHexString(planes)).IsEqualTo("00000000");
        await Assert.That(Convert.ToHexString(redGreenBlueAlpha)).IsEqualTo("FFFFFFFF");
    }

    /// <summary>Checks gray ignoring the transform and validates output aliasing and capacity.</summary>
    /// <param name="cancellationToken">Cancels coding and reconstruction.</param>
    /// <returns>The grayscale and argument assertions.</returns>
    [Test]
    public async Task Decode_GrayAndInvalidOutput_ApplyOnlyNeededWork(CancellationToken cancellationToken)
    {
        const byte Gray = 0x7D;
        var writer = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeGray([Gray], new(1, 1), Quality, writer, cancellationToken);
        var encoded = writer.WrittenSpan.ToArray();
        var samples = new byte[1];
        _ = JpegPdfImages.Decode(encoded, samples, JpegPdfColorTransform.Convert, cancellationToken);
        await Assert.That(samples[0]).IsEqualTo(Gray);
        await Assert.That(() => JpegPdfImages.Decode(encoded, [], JpegPdfColorTransform.Automatic, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => JpegPdfImages.Decode(encoded, encoded, JpegPdfColorTransform.Automatic, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => JpegPdfImages.Decode(encoded, samples, (JpegPdfColorTransform)int.MaxValue, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects a JPEG sample precision that PDF DCTDecode does not expose.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and parsing.</param>
    /// <returns>The precision rejection assertion.</returns>
    [Test]
    public async Task GetInformation_NonByteSamples_RejectsTheFrame(CancellationToken cancellationToken)
    {
        var encoded = await File.ReadAllBytesAsync(Fixture(ExtendedFile), cancellationToken);
        await Assert.That(() => JpegPdfImages.GetInformation(encoded, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks byte output for a 12-bit discrete cosine transform frame against the independent reference raster.</summary>
    /// <param name="token">Cancels fixture loading and sample decoding.</param>
    /// <returns>The planar and display sample comparison.</returns>
    [Test]
    public async Task Decode_CompatibleTwelveBitFrame_MatchesReferenceGray(CancellationToken token)
    {
        const int AverageRoundingTolerance = 1;
        var encoded = await File.ReadAllBytesAsync(Fixture(ExtendedFile), token);
        var reference = await File.ReadAllBytesAsync(Fixture("image-extended-12-reference.png"), token);
        var information = JpegPdfImages.GetInformation(encoded, JpegPdfReadMode.Compatible, token);
        var planes = new byte[information.ByteCount];
        var packed = new byte[information.Size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(reference, packed, token);
        var decoded = JpegPdfImages.Decode(encoded, planes, JpegPdfColorTransform.Automatic, JpegPdfReadMode.Compatible, token);
        await Assert.That(decoded).IsEqualTo(information);
        await Assert.That(information.Components).IsEqualTo(1);
        var error = 0;
        for (var pixel = 0; pixel < planes.Length; pixel++)
        {
            error = Math.Max(error, Math.Abs(planes[pixel] - packed[pixel * ImageSize.PixelBytes]));
        }

        await Assert.That(error).IsLessThanOrEqualTo(AverageRoundingTolerance);
    }

    /// <summary>Checks that an untransformed two-component frame is only accepted in compatibility mode.</summary>
    /// <param name="incomplete">Whether the physical input ends just before the second block's detail code.</param>
    /// <param name="token">Cancels parsing and sample decoding.</param>
    /// <returns>The component and pixel assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_CompatibleTwoComponentFrame_PreservesBothPlanes(bool incomplete, CancellationToken token)
    {
        var encoded = Convert.FromHexString(
            "FFD8FFDB0043000101010101010101010101010101010101010101010101010101010101010101"
            + "0101010101010101010101010101010101010101010101010101010101010101"
            + "FFC0000E080008000802011100021100FFC4002700010100000000000000000000000000000004100100000000000000000000000000000000"
            + "FFDA000A0201000200003F00287FFFD9");
        const int Components = 2;
        const int Midpoint = 128;
        const int SecondAverage = Midpoint + 1;
        const int DetailAndEndMarker = 1 + sizeof(ushort);
        if (incomplete)
        {
            encoded = encoded[..^DetailAndEndMarker];
        }

        await Assert.That(() => JpegPdfImages.GetInformation(encoded, token)).Throws<NotSupportedException>();
        var information = JpegPdfImages.GetInformation(encoded, JpegPdfReadMode.Compatible, token);
        var samples = new byte[information.ByteCount];
        _ = JpegPdfImages.Decode(encoded, samples, JpegPdfColorTransform.Convert, JpegPdfReadMode.Compatible, token);
        var planeLength = information.Size.Width * information.Size.Height;
        await Assert.That(information.Components).IsEqualTo(Components);
        await Assert.That(samples.AsSpan(0, planeLength).IndexOfAnyExcept((byte)Midpoint)).IsEqualTo(-1);
        await Assert.That(samples.AsSpan(planeLength).IndexOfAnyExcept((byte)SecondAverage)).IsEqualTo(-1);
    }

    /// <summary>Checks recovery when the complete final scan has lost all or part of its EOI marker.</summary>
    /// <param name="lostBytes">The number of missing marker bytes.</param>
    /// <param name="token">Cancels fixture loading and decoding.</param>
    /// <returns>The strict rejection and compatible sample comparison.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(sizeof(ushort))]
    public async Task Decode_CompatibleMissingEndMarker_PreservesCompleteScan(int lostBytes, CancellationToken token)
    {
        var encoded = await File.ReadAllBytesAsync(Fixture(BaselineFile), token);
        var information = JpegPdfImages.GetInformation(encoded, token);
        var expected = new byte[information.ByteCount];
        var actual = new byte[expected.Length];
        _ = JpegPdfImages.Decode(encoded, expected, JpegPdfColorTransform.Automatic, token);
        var incomplete = encoded.AsMemory(0, encoded.Length - lostBytes);
        await Assert.That(() => JpegPdfImages.Decode(incomplete.Span, actual, JpegPdfColorTransform.Automatic, token)).Throws<InvalidDataException>();
        _ = JpegPdfImages.Decode(incomplete.Span, actual, JpegPdfColorTransform.Automatic, JpegPdfReadMode.Compatible, token);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Distinguishes a physically incomplete refinement scan from a premature complete marker.</summary>
    /// <param name="token">Cancels fixture loading and decoding.</param>
    /// <returns>The recovered sample and rejection assertions.</returns>
    [Test]
    public async Task Decode_CompatibleProgressiveTail_RejectsPrematureMarker(CancellationToken token)
    {
        var encoded = await File.ReadAllBytesAsync(Fixture(ProgressiveFile), token);
        var information = JpegPdfImages.GetInformation(encoded, token);
        var actual = new byte[information.ByteCount];
        var incomplete = encoded.AsMemory(..^sizeof(uint));
        await Assert.That(() => JpegPdfImages.Decode(incomplete.Span, actual, JpegPdfColorTransform.Automatic, token)).Throws<InvalidDataException>();
        _ = JpegPdfImages.Decode(incomplete.Span, actual, JpegPdfColorTransform.Automatic, JpegPdfReadMode.Compatible, token);
        await Assert.That(actual.AsSpan().IndexOfAnyExcept((byte)0)).IsGreaterThanOrEqualTo(0);

        var prematureMarker = new byte[] { 0xFF, (byte)JpegMarker.EndOfImage };
        byte[] invalid = [.. incomplete.Span, .. prematureMarker];
        Array.Fill(actual, byte.MaxValue);
        await Assert.That(() => JpegPdfImages.Decode(invalid, actual, JpegPdfColorTransform.Automatic, JpegPdfReadMode.Compatible, token)).Throws<InvalidDataException>();
        await Assert.That(actual.AsSpan().IndexOfAnyExcept(byte.MaxValue)).IsEqualTo(-1);
    }

    /// <summary>Checks the RGB component-ID convention when both the PDF dictionary and Adobe APP14 are silent.</summary>
    /// <param name="keepJfif">Whether JFIF overrides the legacy RGB identifier convention.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The strict and compatible colour comparisons.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_CompatibleRedGreenBlueIdentifiers_RespectsJfif(bool keepJfif, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeRedGreenBlue24([0x64, 0xA0, 0x50], new(1, 1), Quality, JpegChromaSubsampling.Yuv444, writer, token);
        var encoded = writer.WrittenSpan.ToArray();
        var header = JpegHeader.Read(encoded, false, token);
        ReadOnlySpan<byte> marker = [0xFF, (byte)JpegMarker.StartOfScan];
        var scanMarker = encoded.AsSpan().IndexOf(marker);
        const int FirstScanComponent = (sizeof(ushort) * 2) + 1;
        const int ScanComponentBytes = sizeof(ushort);
        var frame = encoded.AsSpan(header.ComponentsOffset);
        var scan = encoded.AsSpan(scanMarker + FirstScanComponent);
        var redGreenBlue = "RGB"u8;
        for (var index = 0; index < redGreenBlue.Length; index++)
        {
            frame[index * JpegHeader.ComponentBytes] = redGreenBlue[index];
            scan[index * ScanComponentBytes] = redGreenBlue[index];
        }

        if (!keepJfif)
        {
            ReadOnlySpan<byte> tail = encoded.AsSpan(sizeof(ushort));
            _ = JpegHeader.ReadMarker(ref tail);
            _ = JpegHeader.ReadSegment(ref tail);
            encoded = [.. encoded.AsSpan(0, sizeof(ushort)), .. tail];
        }

        var compatible = new byte[ColorChannels];
        var expected = new byte[ColorChannels];
        var transform = keepJfif ? JpegPdfColorTransform.Convert : JpegPdfColorTransform.None;
        _ = JpegPdfImages.Decode(encoded, expected, transform, token);
        _ = JpegPdfImages.Decode(encoded, compatible, JpegPdfColorTransform.Automatic, JpegPdfReadMode.Compatible, token);
        await Assert.That(compatible.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects an incompatible marker and a buffer size greater than a span can represent.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and parsing.</param>
    /// <returns>The marker and size rejection assertions.</returns>
    [Test]
    public async Task Decode_ImpossibleLayout_RejectsBeforeWriting(CancellationToken cancellationToken)
    {
        const byte CyanMagentaYellowBlackTransform = 2;
        var encoded = await File.ReadAllBytesAsync(Fixture(BaselineFile), cancellationToken);
        var source = WithAdobeMarker(encoded, CyanMagentaYellowBlackTransform);
        var information = JpegPdfImages.GetInformation(source, cancellationToken);
        var destination = new byte[information.ByteCount];
        await Assert.That(() => JpegPdfImages.Decode(source, destination, JpegPdfColorTransform.Automatic, cancellationToken)).Throws<NotSupportedException>();
        var tooLarge = new JpegPdfInformation(new(ushort.MaxValue, ushort.MaxValue), ColorChannels);
        await Assert.That(() => tooLarge.ByteCount).Throws<InvalidDataException>();
    }

    /// <summary>Checks SIMD and scalar row lengths against the colour formulas in Adobe Technical Note 5116.</summary>
    /// <param name="cancellationToken">Cancels generated colour conversion.</param>
    [Test]
    public void TransformPdfPlanes_GeneratedSamples_MatchColorEquations(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 93;
        const int Height = 3;
        const int Cases = 200;
        Gen.Select(Gen.Int[1, MaximumWidth], Gen.Bool, Gen.Int, static (width, cyanMagentaYellowBlack, seed) => new ColorSample(new(width, Height), cyanMagentaYellowBlack, seed))
            .Sample(sample => CheckGeneratedPlanes(sample, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Runs the in-place transform on a generated sample and verifies the resulting planes.</summary>
    /// <param name="sample">The generated layout, mode and sequence.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>Whether all converted values match the equations.</returns>
    private static bool CheckGeneratedPlanes(ColorSample sample, CancellationToken cancellationToken)
    {
        var (size, cyanMagentaYellowBlack, seed) = sample;
        var count = size.Width * size.Height;
        var source = new byte[count * ColorChannels];
        new SeededRandom(seed).NextBytes(source);
        var actual = source.ToArray();
        JpegPixels.TransformPdfPlanes(actual, size, cyanMagentaYellowBlack, cancellationToken);
        return MatchesConversion(source, actual, count, cyanMagentaYellowBlack);
    }

    /// <summary>Compares the fixed-point conversion with the independent reference equations.</summary>
    /// <param name="source">The input YCbCr planes.</param>
    /// <param name="actual">The output RGB or CMY planes.</param>
    /// <param name="count">The sample count per plane.</param>
    /// <param name="cyanMagentaYellowBlack">Whether the colour channels are complemented.</param>
    /// <returns>Whether each sample is within one quantization level.</returns>
    private static bool MatchesConversion(ReadOnlySpan<byte> source, ReadOnlySpan<byte> actual, int count, bool cyanMagentaYellowBlack)
    {
        const int Center = 128;
        const double RedFromChromaRed = 1.402;
        const double GreenFromChromaBlue = 0.3441363;
        const double GreenFromChromaRed = 0.71413636;
        const double BlueFromChromaBlue = 1.772;
        var third = count + count;
        for (var index = 0; index < count; index++)
        {
            var y = source[index];
            var chromaBlue = source[count + index] - Center;
            var chromaRed = source[third + index] - Center;
            if (!WithinByte(y + (RedFromChromaRed * chromaRed), actual[index], cyanMagentaYellowBlack)
                || !WithinByte(y - (GreenFromChromaBlue * chromaBlue) - (GreenFromChromaRed * chromaRed), actual[count + index], cyanMagentaYellowBlack)
                || !WithinByte(y + (BlueFromChromaBlue * chromaBlue), actual[third + index], cyanMagentaYellowBlack))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Accounts for the final eight-bit rounding and optional complement.</summary>
    /// <param name="value">The unclamped reference channel.</param>
    /// <param name="actual">The reconstructed sample.</param>
    /// <param name="cyanMagentaYellowBlack">Whether to compare complemented values.</param>
    /// <returns>Whether the rounding difference is at most one level.</returns>
    private static bool WithinByte(double value, byte actual, bool cyanMagentaYellowBlack) =>
        Math.Abs(Math.Clamp((int)Math.Round(value), 0, byte.MaxValue) - (cyanMagentaYellowBlack ? byte.MaxValue - actual : actual)) <= 1;

    /// <summary>Compares the planar samples with packed RGBA's colour channels.</summary>
    /// <param name="source">The planar RGB output with one unused byte at the end.</param>
    /// <param name="packed">The packed reference samples.</param>
    /// <returns>Whether every colour sample matches.</returns>
    private static bool MatchesRedGreenBlue(ReadOnlySpan<byte> source, ReadOnlySpan<byte> packed)
    {
        var count = packed.Length / ImageSize.PixelBytes;
        for (var component = 0; component < ColorChannels; component++)
        {
            for (var index = 0; index < count; index++)
            {
                if (source[(component * count) + index] != packed[(index * ImageSize.PixelBytes) + component])
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Places a minimal Adobe APP14 segment after the start-of-image marker.</summary>
    /// <param name="source">A JPEG without an existing Adobe segment.</param>
    /// <param name="transform">The transform value to insert.</param>
    /// <returns>A JPEG with the requested embedded transform.</returns>
    private static byte[] WithAdobeMarker(ReadOnlySpan<byte> source, byte transform)
    {
        const int StartOfImageBytes = sizeof(ushort);
        ReadOnlySpan<byte> marker = [0xFF, 0xEE, 0, 0x0E, 0x41, 0x64, 0x6F, 0x62, 0x65, 0, 0x65, 0, 0, 0, 0, transform];
        var encoded = new byte[source.Length + marker.Length];
        source[..StartOfImageBytes].CopyTo(encoded);
        marker.CopyTo(encoded.AsSpan(StartOfImageBytes));
        source[StartOfImageBytes..].CopyTo(encoded.AsSpan(StartOfImageBytes + marker.Length));
        return encoded;
    }

    /// <summary>Removes the fixed-size Adobe marker written by the managed encoder.</summary>
    /// <param name="source">The generated Adobe JPEG.</param>
    /// <returns>The JPEG without APP14.</returns>
    private static byte[] WithoutAdobeMarker(ReadOnlySpan<byte> source)
    {
        const int PrefixBytes = sizeof(ushort) + sizeof(ushort);
        const int MarkerBytes = PrefixBytes + AdobeTransformOffset + 1;
        var start = source.IndexOf("Adobe"u8) - PrefixBytes;
        var encoded = new byte[source.Length - MarkerBytes];
        source[..start].CopyTo(encoded);
        source[(start + MarkerBytes)..].CopyTo(encoded.AsSpan(start));
        return encoded;
    }

    /// <summary>Gets an image from the restored fixture bundle.</summary>
    /// <param name="name">The file name in the fixture manifest.</param>
    /// <returns>The restored file path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>A generated set of colour planes.</summary>
    /// <param name="Size">The sample geometry.</param>
    /// <param name="CyanMagentaYellowBlack">Whether to complement the converted colours.</param>
    /// <param name="Seed">The sample sequence.</param>
    private readonly record struct ColorSample(ImageSize Size, bool CyanMagentaYellowBlack, int Seed);
}
