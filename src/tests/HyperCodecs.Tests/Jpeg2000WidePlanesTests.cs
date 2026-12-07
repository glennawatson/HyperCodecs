// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks native reconstruction with magnitudes wider than a signed integer.</summary>
public sealed class Jpeg2000WidePlanesTests
{
    /// <summary>The greatest sample precision allowed by SIZ.</summary>
    private const int Precision = 38;

    /// <summary>A 37-plane coefficient with both high and low one bits.</summary>
    private const long Magnitude = 0x1A_3050_7183;

    /// <summary>A quantized coefficient whose reconstruction is above single-precision accuracy.</summary>
    private const long LossyMagnitude = 0x1730_F715;

    /// <summary>Checks native-precision opacity division at the public image entry point.</summary>
    /// <param name="token">Cancels encoding and reconstruction.</param>
    /// <returns>The exact straight RGBA assertion.</returns>
    [Test]
    public async Task DecodeImage_ThirtyEightBitAssociatedOpacity_PreservesStraightDisplayValues(CancellationToken token)
    {
        const int Width = 2;
        const long HalfRange = 1L << (Precision - 1);
        const long QuarterRange = HalfRange >> 1;
        const long EighthRange = QuarterRange >> 1;
        var size = new ImageSize(Width, 1);
        var precision = new Jpeg2000SamplePrecision(Precision, false);
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, precision), new(size, Width, 0, 0, 1, 1, precision)];
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.Premultiplied, default);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeWidePlanarJp2([QuarterRange, EighthRange, HalfRange, QuarterRange], size, planes, Jpeg2000EncodingOptions.Default, file, writer, token);
        var actual = new byte[size.RgbaByteCount];
        var decodedSize = ImageDecoders.Decode(writer.WrittenMemory, actual, token);
        ReadOnlySpan<byte> expected = [0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80, 0x40];
        var matches = actual.AsSpan().SequenceEqual(expected);
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks both wide packed byte widths against the native planar writer.</summary>
    /// <param name="bits">The unsigned sample precision.</param>
    /// <param name="token">Cancels coding and reconstruction.</param>
    /// <returns>The coded byte and decoded sample assertions.</returns>
    [Test]
    [Arguments(25)]
    [Arguments(32)]
    [Arguments(33)]
    [Arguments(38)]
    public async Task EncodePackedCodestream_WideUnsignedSamples_MatchesPlanar(int bits, CancellationToken token)
    {
        const int Width = 11;
        const int Height = 7;
        const int Components = 3;
        const int Pixels = Width * Height;
        const int TileWidth = 8;
        const int TileHeight = 5;
        const int DeltaShift = 4;
        const int Half = 2;
        var size = new ImageSize(Width, Height);
        var bytes = ((bits - 1) / Jpeg2000SamplePrecision.ByteBits) + 1;
        var packed = new byte[Pixels * Components * bytes];
        var planar = new long[Pixels * Components];
        var planes = new Jpeg2000ComponentPlane[Components];
        var midpoint = 1L << (bits - 1);
        for (var channel = 0; channel < Components; channel++)
        {
            var planeOffset = channel * Pixels;
            planes[channel] = new(size, planeOffset, 0, 0, 1, 1, new(bits, false));
            for (var pixel = 0; pixel < Pixels; pixel++)
            {
                var offset = ((pixel * Components) + channel) * bytes;
                var sample = midpoint + ((channel - 1) * (midpoint >> DeltaShift)) + (pixel - (Pixels / Half));
                planar[planeOffset + pixel] = sample;
                for (var field = bytes - 1; field >= 0; field--)
                {
                    packed[offset + field] = (byte)sample;
                    sample >>= Jpeg2000SamplePrecision.ByteBits;
                }
            }
        }

        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = 1, TileSize = new(TileWidth, TileHeight), ColorTransform = true };
        var layout = new Jpeg2000PackedLayout(size, Components, bits);
        var packedOutput = new ArrayBufferWriter<byte>();
        var planarOutput = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(packed, layout, options, packedOutput, token);
        Jpeg2000Encoder.EncodeWidePlanarCodestream(planar, size, planes, options, planarOutput, token);
        var decoded = new long[planar.Length];
        _ = Jpeg2000Decoder.DecodeWidePlanar(packedOutput.WrittenSpan, decoded, token);
        await Assert.That(packedOutput.WrittenSpan.SequenceEqual(planarOutput.WrittenSpan)).IsTrue();
        await Assert.That(decoded.AsSpan().SequenceEqual(planar)).IsTrue();
    }

    /// <summary>Rejects bits set in the padding of a wide unsigned packed sample.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>The range assertion.</returns>
    [Test]
    public async Task EncodePackedCodestream_PackedValueExceedsPrecision_Rejects(CancellationToken token)
    {
        const int Bits = 25;
        var layout = new Jpeg2000PackedLayout(new(1, 1), 1, Bits);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Jpeg2000Encoder.EncodePackedCodestream([0x02, 0, 0, 0], layout, Jpeg2000EncodingOptions.Default, writer, token))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks the first and later refinement decisions, sign, level shift and exact output length.</summary>
    /// <param name="signed">Whether the image uses signed samples.</param>
    /// <param name="negative">Whether the centred coefficient is negative.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The descriptor validation and exact sample assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task DecodeWidePlanar_ThirtyEightBits_PreservesAllPlanes(bool signed, bool negative, CancellationToken token)
    {
        var encoded = OneSample(signed, negative, irreversible: false);
        long[] output = [0, long.MaxValue];
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[1];
        var info = Jpeg2000Decoder.GetWidePlanarInfo(encoded.WrittenSpan, planes, token);
        var precision = planes[0].Precision;
        var decoded = Jpeg2000Decoder.DecodeWidePlanar(encoded.WrittenSpan, output, token);
        var expected = (negative ? -Magnitude : Magnitude) + (signed ? 0 : 1L << (Precision - 1));
        await Assert.That(precision).IsEqualTo(new(Precision, signed));
        await Assert.That(decoded).IsEqualTo(info);
        await Assert.That(output[0]).IsEqualTo(expected);
        await Assert.That(output[1]).IsEqualTo(long.MaxValue);
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(encoded.WrittenSpan, new int[1], token)).Throws<NotSupportedException>();
    }

    /// <summary>Compares wide and ordinary tile lifting for a layered, subsampled file.</summary>
    /// <param name="reduction">The number of finest resolutions to discard.</param>
    /// <param name="token">Cancels encoding or decoding.</param>
    /// <returns>The sample and layout comparisons.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task DecodeWidePlanar_LayeredTiles_MatchesOrdinarySamples(int reduction, CancellationToken token)
    {
        const int Levels = 2;
        const int Tile = 15;
        const int Width = 39;
        const int Height = 27;
        const int ChromaDivisor = 2;
        var shape = new Jpeg2000SubsampledInputOptions(new(Width, Height), new(Tile, Tile), Levels, 0x02, Jpeg2000Progression.Pcrl, true, true);
        var encoded = Jpeg2000SubsampledInput.Build(shape, [new(1, 1), new(ChromaDivisor, 1)], token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[0x02];
        var layout = Jpeg2000Decoder.GetWidePlanarInfo(encoded, planes, reduction, token);
        var narrow = new int[layout.SampleCount];
        var wide = new long[layout.SampleCount];
        await Assert.That(Jpeg2000Decoder.DecodePlanar(encoded, narrow, reduction, token)).IsEqualTo(layout);
        await Assert.That(Jpeg2000Decoder.DecodeWidePlanar(encoded, wide, reduction, token)).IsEqualTo(layout);
        await Assert.That(wide.SequenceEqual(Array.ConvertAll(narrow, static value => (long)value))).IsTrue();
    }

    /// <summary>Checks the writer against independently ordered Annex D symbols at the precision limit.</summary>
    /// <param name="signed">Whether the component uses signed samples.</param>
    /// <param name="negative">Whether the centered coefficient is negative.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The exact codestream comparison.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task EncodeWidePlanarCodestream_ThirtyEightBits_MatchesAnnexDDecisions(bool signed, bool negative, CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var plane = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Precision, signed));
        var sample = (negative ? -Magnitude : Magnitude) + (signed ? 0 : 1L << (Precision - 1));
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeWidePlanarCodestream([sample], size, [plane], Jpeg2000EncodingOptions.Default, output, token);
        await Assert.That(output.WrittenSpan.SequenceEqual(OneSample(signed, negative, irreversible: false).WrittenSpan)).IsTrue();
    }

    /// <summary>Checks the exact midpoint of a sample decoded with an explicitly signalled irreversible exponent.</summary>
    /// <param name="negative">Whether the centered coefficient is negative.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The T.800 E-6 sample comparison.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeWidePlanar_Irreversible_UsesTheNativeQuantizerMidpoint(bool negative, CancellationToken token)
    {
        const int Exponent = 31;
        const long Step = 1L << (Precision - Exponent);
        var encoded = OneSample(signed: true, negative, irreversible: true);
        var samples = new long[1];
        _ = Jpeg2000Decoder.DecodeWidePlanar(encoded.WrittenSpan, samples, token);
        var expectedMagnitude = (LossyMagnitude * Step) + (Step >> 1);
        await Assert.That(samples[0]).IsEqualTo(negative ? -expectedMagnitude : expectedMagnitude);
    }

    /// <summary>Verifies that the widened tag keeps all 37 magnitude bits even when the coded position exceeds 64 bits.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The normalized Maxshift sample comparison.</returns>
    [Test]
    public async Task DecodeWidePlanar_Maxshift_RestoresLongMagnitudeBeforeLevelShift(CancellationToken token)
    {
        const byte RegionShift = 100;
        const long Expected = (1L << (Precision - 1)) - Magnitude;
        var encoded = OneSample(signed: false, negative: true, irreversible: false, shift: RegionShift);
        var sample = new long[1];
        _ = Jpeg2000Decoder.DecodeWidePlanar(encoded.WrittenSpan, sample, token);
        await Assert.That(sample[0]).IsEqualTo(Expected);
    }

    /// <summary>Verifies pass counts greater than 255 with a 255-bit shift and a shared arithmetic codeword.</summary>
    /// <param name="token">Cancels building and decoding.</param>
    /// <returns>The native sample comparison.</returns>
    [Test]
    public async Task DecodeWidePlanar_MaximumShift_ReassemblesLayeredPasses(CancellationToken token)
    {
        var encoded = Jpeg2000RegionInput.BuildWide(token);
        var sample = new long[1];
        _ = Jpeg2000Decoder.DecodeWidePlanar(encoded, sample, token);
        const long Expected = (1L << (Jpeg2000SamplePrecision.ByteBits - 1)) + 1;
        await Assert.That(sample[0]).IsEqualTo(Expected);
    }

    /// <summary>Verifies long lifting, planar colour differences and split codewords across odd tile boundaries.</summary>
    /// <param name="extended">Whether to use the JPX wrapper rather than JP2.</param>
    /// <param name="lossy">Whether to use the irreversible wavelet and colour transform.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The declared plane precision and exact sample assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task EncodeWidePlanarFile_ColorTransform_RoundTripsLayeredTiles(bool extended, bool lossy, CancellationToken token)
    {
        const int Width = 39;
        const int Height = 27;
        const int Tile = 15;
        const int Levels = 2;
        const ushort Layers = 3;
        const int Components = 3;
        const int Area = Width * Height;
        const long Midpoint = 1L << (Precision - 1);
        const long Step = 0x0249_F013;
        var size = new ImageSize(Width, Height);
        var input = new long[Components * Area];
        var descriptors = new Jpeg2000ComponentPlane[Components];
        for (var channel = 0; channel < Components; channel++)
        {
            var offset = channel * Area;
            descriptors[channel] = new(size, offset, 0, 0, 1, 1, new(Precision, false));
            for (var index = 0; index < Area; index++)
            {
                input[offset + index] = Midpoint + (((((channel + 1) * index) % Tile) - Tile) * Step) + index;
            }
        }

        var options = new Jpeg2000EncodingOptions(Levels, new(Tile, Tile), default, Layers, lossy ? Jpeg2000EncodeQuantization.MinimumStep : 0)
        {
            Progression = Jpeg2000Progression.Rpcl,
            ColorTransform = true,
            BlockStyle = Jpeg2000BlockStyle.Bypass | Jpeg2000BlockStyle.ResetContexts,
        };
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.Srgb, Jpeg2000AlphaAssociation.None, default);
        var encoded = new ArrayBufferWriter<byte>();
        if (extended)
        {
            Jpeg2000Encoder.EncodeWidePlanarJpx(input, size, descriptors, options, file, encoded, token);
        }
        else
        {
            Jpeg2000Encoder.EncodeWidePlanarJp2(input, size, descriptors, options, file, encoded, token);
        }

        var actual = new long[input.Length];
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[Components];
        var info = Jpeg2000Decoder.GetWidePlanarInfo(encoded.WrittenSpan, planes, token);
        await Assert.That(planes.SequenceEqual(descriptors)).IsTrue();
        await Assert.That(Jpeg2000Decoder.DecodeWidePlanar(encoded.WrittenSpan, actual, token)).IsEqualTo(info);
        var maximumError = 0L;
        for (var index = 0; index < actual.Length; index++)
        {
            maximumError = Math.Max(maximumError, Math.Abs(actual[index] - input[index]));
        }

        // Allow one normalized sample unit after two levels of lifting and colour conversion.
        const long LossyErrorLimit = 1L << (Precision - Jpeg2000SamplePrecision.ByteBits);
        await Assert.That(maximumError).IsLessThanOrEqualTo(lossy ? LossyErrorLimit : 0);
    }

    /// <summary>Rejects an in-range sample whose centered coefficient cannot be represented by the chosen coding style.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The coefficient range assertion.</returns>
    [Test]
    public async Task EncodeWidePlanarCodestream_TooManyMagnitudePlanes_RejectsWithoutTruncating(CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var descriptor = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Precision, false));
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Jpeg2000Encoder.EncodeWidePlanarCodestream([0L], size, [descriptor], Jpeg2000EncodingOptions.Default, writer, token))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Builds a 1-by-1 codestream from the isolated coefficient's Annex D decisions.</summary>
    /// <param name="signed">Whether the component uses signed samples.</param>
    /// <param name="negative">Whether the arithmetic bitstream codes a negative coefficient.</param>
    /// <param name="irreversible">Whether QCD specifies an exponent with the 9/7 transform.</param>
    /// <returns>The complete codestream.</returns>
    private static ArrayBufferWriter<byte> OneSample(bool signed, bool negative, bool irreversible) => OneSample(signed, negative, irreversible, 0);

    /// <summary>Builds a 1-by-1 codestream, optionally shifting all its coded planes into the ROI interval.</summary>
    /// <param name="signed">Whether the component uses signed samples.</param>
    /// <param name="negative">Whether the arithmetic bitstream codes a negative coefficient.</param>
    /// <param name="irreversible">Whether QCD specifies an exponent with the 9/7 transform.</param>
    /// <param name="shift">The Maxshift offset, or zero without a region of interest.</param>
    /// <returns>The complete codestream.</returns>
    private static ArrayBufferWriter<byte> OneSample(bool signed, bool negative, bool irreversible, byte shift)
    {
        const int PacketCapacity = 96;
        var size = new ImageSize(1, 1);
        var output = new ArrayBufferWriter<byte>();
        ReadOnlySpan<byte> quantization = irreversible ? [0xE2, 0xF8, 0] : [0xE0, 0xF8];
        var descriptors = new Jpeg2000ComponentPlane(size, 0, 0, 0, 1, 1, new(Precision, signed));
        var options = Jpeg2000EncodingOptions.Default with { QuantizationStep = irreversible ? 1 : 0 };
        Jpeg2000EncodeHeaders.WritePlanarMain(output, size, [descriptors], options, [], quantization, quantization.Length);
        if (shift != 0)
        {
            output.Write<byte>([0xFF, 0x5E, 0, 0x05, 0, 0, shift]);
        }

        Span<byte> packet = stackalloc byte[PacketCapacity];
        var writer = new Jpeg2000MqWriter(packet[Jpeg2000EncodePacket.MaxHeaderBytes..]);
        var magnitude = irreversible ? LossyMagnitude : Magnitude;
        var depth = BitOperations.Log2((ulong)magnitude) + 1;
        byte significance = 0x08;
        byte sign = 0;
        byte firstRefinement = 0;
        byte laterRefinement = 0;
        writer.Write(ref significance, 1);
        writer.Write(ref sign, negative ? 1 : 0);
        const int FirstRefinementOffset = 2;
        const int LaterRefinementOffset = 3;
        writer.Write(ref firstRefinement, (int)((magnitude >> (depth - FirstRefinementOffset)) & 1));
        for (var plane = depth - LaterRefinementOffset; plane >= 0; plane--)
        {
            writer.Write(ref laterRefinement, (int)((magnitude >> plane) & 1));
        }

        var payload = writer.Finish();
        var header = new Jpeg2000PacketHeaderWriter();
        header.Write(1, 1);
        header.Write(1, 1);
        header.Write(0, Jpeg2000Quantization.MaximumNominalBitPlanes - depth);
        header.Write(1, 1);
        var lengthBits = Jpeg2000Packet.InitialLengthBits;
        header.WriteContribution(Jpeg2000CodingPasses.Count(depth), payload.Length, ref lengthBits);
        var packed = header.Complete();
        packed.CopyTo(packet);
        payload.CopyTo(packet[packed.Length..]);
        Jpeg2000EncodeHeaders.WriteTile(output, 0, packet[..(packed.Length + payload.Length)]);
        output.Write(Jpeg2000EncodeHeaders.EndMarker);
        return output;
    }
}
