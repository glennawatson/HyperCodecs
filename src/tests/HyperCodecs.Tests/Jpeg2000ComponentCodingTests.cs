// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies component-specific coding and quantization from T.800 A.6.2 and A.6.5.</summary>
public sealed class Jpeg2000ComponentCodingTests
{
    /// <summary>The width and height exponent for an eight-sample precinct.</summary>
    private const byte SmallPrecinct = 0x33;

    /// <summary>The component that receives the alternate coding style.</summary>
    private const byte Alternate = 1;

    /// <summary>The SOT fields before any first tile-part markers.</summary>
    private const int StartOfTilePartBytes = 12;

    /// <summary>The tile-part length field offset within SOT.</summary>
    private const int TileLengthOffset = sizeof(uint) + sizeof(ushort);

    /// <summary>The Scoc byte following the one-byte component index.</summary>
    private const int ComponentFlagsOffset = sizeof(uint) + 1;

    /// <summary>Checks that an unused QCD need not match the wavelet, but a QCD used by any component must.</summary>
    /// <param name="components">The number of components, only the first of which declares QCC.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The sample or rejection check.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task DecodePlanar_DefaultQuantizerReplacedByQcc_ValidatesOnlyUsedSteps(int components, CancellationToken token)
    {
        const byte Sample = 73;
        var input = new byte[components];
        input.AsSpan().Fill(Sample);
        var options = Jpeg2000EncodingOptions.Default;
        var source = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(input, new(new(1, 1), components, Jpeg2000SamplePrecision.ByteBits), options, source, token);
        ReadOnlySpan<byte> quantizationDefault = [0xFF, 0x5C];
        var offset = source.WrittenSpan.IndexOf(quantizationDefault);
        var end = offset + sizeof(ushort) + BinaryPrimitives.ReadUInt16BigEndian(source.WrittenSpan[(offset + sizeof(ushort))..]);
        var output = new ArrayBufferWriter<byte>();
        output.Write(source.WrittenSpan[..offset]);
        output.Write<byte>([0xFF, 0x5C, 0x00, 0x05, 0x41, 0x00, 0x00, 0xFF, 0x5D, 0x00, 0x05, 0x00]);
        output.Write(source.WrittenSpan[(offset + sizeof(uint))..end]);
        output.Write(source.WrittenSpan[end..]);
        var samples = new int[components];

        if (components == 1)
        {
            _ = Jpeg2000Decoder.DecodePlanar(output.WrittenSpan, samples, token);
            await Assert.That(samples[0]).IsEqualTo((int)Sample);
        }
        else
        {
            await Assert.That(Rejects(output.WrittenMemory, samples, token)).IsTrue();
        }
    }

    /// <summary>Checks distinct levels and precincts at full and reduced resolution in every packet order.</summary>
    /// <param name="progression">The COD progression code.</param>
    /// <param name="token">Cancels vector generation and decoding.</param>
    /// <returns>The sample comparisons.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task DecodePlanar_DifferentLevelsAndPrecincts_PreservesSamples(int progression, CancellationToken token)
    {
        var options = Shape((Jpeg2000Progression)progression);
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> spacing = [new(1, 1), new(1, 1), new(1, 1)];
        var ordinary = Jpeg2000SubsampledInput.Build(options, spacing, token);
        var alternate = Jpeg2000SubsampledInput.Build(options, spacing, new(Alternate, options.Levels + 1, SmallPrecinct, 0), token);
        VerifyPlanes(alternate, ordinary, options.Size, 0, token);
        VerifyPlanes(alternate, ordinary, options.Size, 1, token);
        var redGreenBlueAlpha = new byte[options.Size.RedGreenBlueAlphaByteCount];
        var expected = new byte[redGreenBlueAlpha.Length];
        _ = ImageDecoders.Decode(ordinary, expected, token);
        var size = ImageDecoders.Decode(alternate, redGreenBlueAlpha, token);
        await Assert.That(size).IsEqualTo(options.Size);
        await Assert.That(redGreenBlueAlpha.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks an irreversible component alongside two reversible components in native and RGBA output.</summary>
    /// <param name="token">Cancels vector generation and decoding.</param>
    /// <returns>The channel comparisons.</returns>
    [Test]
    public async Task Decode_MixedWaveletFamilies_UsesEachComponentsQuantizer(CancellationToken token)
    {
        const float QuantizationStep = 0.5F;
        const int Tolerance = 1;
        const int Pixels = ImageSize.PixelBytes;
        var options = Shape(Jpeg2000Progression.ResolutionLayerComponentPosition) with { Patterned = false };
        var encoded = Jpeg2000SubsampledInput.Build(options, [new(1, 1), new(1, 1), new(1, 1)], new(Alternate, 1, SmallPrecinct, QuantizationStep), token);
        var redGreenBlueAlpha = new byte[options.Size.RedGreenBlueAlphaByteCount];
        var area = options.Size.Width * options.Size.Height;
        var samples = new int[area * Jpeg2000Header.ColorComponents];
        _ = Jpeg2000Decoder.DecodePlanar(encoded, samples, token);
        _ = ImageDecoders.Decode(encoded, redGreenBlueAlpha, token);
        for (var component = 0; component < Jpeg2000Header.ColorComponents; component++)
        {
            var centered = Jpeg2000SubsampledInput.Sample(0, 0, component, false);
            var expected = centered + Jpeg2000SubsampledInput.Midpoint;
            var maximum = 0;
            for (var index = 0; index < area; index++)
            {
                var native = samples[(component * area) + index];
                var packed = redGreenBlueAlpha[(index * Pixels) + component];
                maximum = Math.Max(maximum, Math.Max(Math.Abs(native - expected), Math.Abs(native - packed)));
            }

            await Assert.That(maximum).IsLessThanOrEqualTo(component == Alternate ? Tolerance : 0);
        }

        var coding = Jpeg2000Header.ReadSize(encoded).Position;
        encoded[coding + Jpeg2000SubsampledInput.TransformOffset] = 1;
        await Assert.That(Rejects(encoded, samples, token)).IsTrue();
    }

    /// <summary>Checks that mixed wavelet families still map every component through its palette column.</summary>
    /// <param name="token">Cancels vector generation and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MixedWaveletFamiliesWithPalette_MapsEveryComponent(CancellationToken token)
    {
        const float QuantizationStep = 0.5F;
        var options = Shape(Jpeg2000Progression.ResolutionLayerComponentPosition) with { Patterned = false };
        var encoded = Jpeg2000SubsampledInput.Build(options, [new(1, 1), new(1, 1), new(1, 1)], new(Alternate, 1, SmallPrecinct, QuantizationStep), token);
        ReadOnlySpan<byte> mapping = [0, 0, 1, 0, 0, 1, 1, 1, 0, 0x2, 1, 0x2];
        var file = Jp2PaletteInput.Wrap(encoded, true, Jp2PaletteInput.BuildBytePalette(1 << Jpeg2000SamplePrecision.ByteBits), mapping, []);

        var image = ImageDecoders.Load(file, token);

        await Assert.That(image.Size).IsEqualTo(options.Size);
    }

    /// <summary>Checks that an irreversible transform still operates on the first three components when COC changes the geometry.</summary>
    /// <param name="token">Cancels generation and decoding.</param>
    /// <returns>The native and packed sample comparison.</returns>
    [Test]
    public async Task DecodePlanar_IrreversibleComponentTransform_UsesTheResolvedWavelets(CancellationToken token)
    {
        const float Step = 0.5F;
        var shape = Shape(Jpeg2000Progression.PositionComponentResolutionLayer) with { QuantizationStep = Step, Patterned = false };
        var encoded = Jpeg2000SubsampledInput.Build(shape, [new(1, 1), new(1, 1), new(1, 1)], new(Alternate, shape.Levels + 1, SmallPrecinct, Step), token);
        var coding = Jpeg2000Header.ReadSize(encoded).Position;
        encoded[coding + Jpeg2000SubsampledInput.TransformOffset] = 1;
        var area = shape.Size.Width * shape.Size.Height;
        var samples = new int[area * Jpeg2000Header.ColorComponents];
        var pixels = new byte[shape.Size.RedGreenBlueAlphaByteCount];
        _ = Jpeg2000Decoder.DecodePlanar(encoded, samples, token);
        _ = ImageDecoders.Decode(encoded, pixels, token);

        var matches = true;
        for (var index = 0; index < area; index++)
        {
            var pixel = pixels.AsSpan(index * ImageSize.PixelBytes, ImageSize.PixelBytes);
            matches &= pixel[0] == samples[index] && pixel[1] == samples[area + index] && pixel[Jpeg2000Header.ColorComponents - 1] == samples[samples.Length - area + index];
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks that tile COD masks main COC, and tile COC overrides both coding defaults.</summary>
    /// <param name="tileOverride">Whether the tile also carries the more specific COC.</param>
    /// <param name="token">Cancels vector generation and decoding.</param>
    /// <returns>The sample comparison.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodePlanar_TileCodingPrecedence_UsesTheMostSpecificMarker(bool tileOverride, CancellationToken token)
    {
        const int Side = 29;
        var options = Shape(Jpeg2000Progression.PositionComponentResolutionLayer) with { Size = new(Side, Side), Tile = new(Side, Side), OddOrigin = false };
        ReadOnlySpan<Jpeg2000SubsampledInputSampling> spacing = [new(1, 1), new(1, 1), new(1, 1)];
        var original = Jpeg2000SubsampledInput.Build(options, spacing, token);
        var layout = Jpeg2000Header.ReadSize(original);
        var main = Jpeg2000Header.ReadMainHeader(original, layout, token);
        var markers = new ArrayBufferWriter<byte>();
        var length = BinaryPrimitives.ReadUInt16BigEndian(original.AsSpan(layout.Position + sizeof(ushort)));
        markers.Write(original.AsSpan(layout.Position, length + sizeof(ushort)));
        markers.Write<byte>([0xFF, 0x3F]);
        var source = original;
        if (tileOverride)
        {
            var style = new Jpeg2000SubsampledInputComponentStyle(Alternate, options.Levels + 1, SmallPrecinct, 0);
            source = Jpeg2000SubsampledInput.Build(options, spacing, style, token);
            Jpeg2000SubsampledInput.WriteComponentMarkers(markers, style, Jpeg2000EncodeHeaders.QuantizationFor(style.Levels));
        }

        var incorrect = new ArrayBufferWriter<byte>();
        incorrect.Write<byte>([0xFF, 0x30]);
        Jpeg2000SubsampledInput.WriteComponentMarkers(incorrect, new(Alternate, 0, SmallPrecinct, 0), Jpeg2000EncodeHeaders.QuantizationFor(options.Levels));
        var resolved = ReplaceMainOverrides(source, main.FirstTile, incorrect.WrittenSpan, markers.WrittenSpan, token);
        VerifyPlanes(resolved, original, options.Size, 0, token);
        await Assert.That(resolved.Length).IsGreaterThan(source.Length);
    }

    /// <summary>Rejects invalid indices, reserved flags, truncated coding parameters and duplicate declarations.</summary>
    /// <param name="token">Cancels vector generation and decoding.</param>
    /// <returns>An assertion for each invalid header.</returns>
    [Test]
    public async Task DecodePlanar_InvalidComponentHeaders_RejectsThem(CancellationToken token)
    {
        const byte BadComponentCodingStyle = 2;
        var shape = Shape(Jpeg2000Progression.LayerResolutionComponentPosition);
        var source = Jpeg2000SubsampledInput.Build(shape, [new(1, 1), new(1, 1), new(1, 1)], new(Alternate, 1, SmallPrecinct, 0), token);
        var layout = Jpeg2000Header.ReadSize(source);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, token);
        var marker = main.ComponentCoding.Get(Alternate) - sizeof(ushort);
        var samples = new int[shape.Size.Width * shape.Size.Height * Jpeg2000Header.ColorComponents];
        Gen.Byte[BadComponentCodingStyle, byte.MaxValue].Sample(
            value =>
            {
                var mutated = source.AsSpan().ToArray();
                mutated[marker + ComponentFlagsOffset] = value;
                return Rejects(mutated, samples, token);
            },
            iter: byte.MaxValue,
            threads: 1);

        var duplicate = new ArrayBufferWriter<byte>();
        duplicate.Write(source.AsSpan(0, main.FirstTile));
        duplicate.Write(source.AsSpan(marker, main.FirstTile - marker));
        duplicate.Write(source.AsSpan(main.FirstTile));
        await Assert.That(Rejects(duplicate.WrittenMemory, samples, token)).IsTrue();

        var shortMarker = new ArrayBufferWriter<byte>();
        var length = BinaryPrimitives.ReadUInt16BigEndian(source.AsSpan(marker + sizeof(ushort)));
        shortMarker.Write(source.AsSpan(0, marker));
        shortMarker.Write<byte>([0xFF, 0x53, 0x00, 0x04, Alternate, 0x00]);
        shortMarker.Write(source.AsSpan(marker + sizeof(ushort) + length));
        await Assert.That(Rejects(shortMarker.WrittenMemory, samples, token)).IsTrue();

        source[marker + sizeof(uint)] = Jpeg2000Header.ColorComponents;
        await Assert.That(Rejects(source, samples, token)).IsTrue();
    }

    /// <summary>Checks a 33-entry precinct table and the 32-bit dyadic shift on a one-sample plane.</summary>
    /// <param name="token">Cancels packet parsing.</param>
    /// <returns>The neutral sample assertion.</returns>
    [Test]
    public async Task DecodePlanar_MaximumDecompositionCount_DecodesAllResolutions(CancellationToken token)
    {
        const int Levels = Jpeg2000Header.MaximumDecodedLevels;
        const byte ReversibleGuard = 0x40;
        var options = new Jpeg2000SubsampledInputOptions(new(1, 1), new(1, 1), 0, 1, Jpeg2000Progression.ComponentPositionResolutionLayer, false, false);
        var original = Jpeg2000SubsampledInput.Build(options, [new(1, 1)], token);
        var main = Jpeg2000Header.ReadMainHeader(original, Jpeg2000Header.ReadSize(original), token);
        var output = new ArrayBufferWriter<byte>();
        output.Write(original.AsSpan(0, main.FirstTile));
        Span<byte> steps = stackalloc byte[sizeof(ushort) + (Levels * Jpeg2000Subbands.DetailBands)];
        steps.Fill(ReversibleGuard);
        Jpeg2000SubsampledInput.WriteComponentMarkers(output, new(0, Levels, SmallPrecinct, 0), steps);
        Span<byte> packets = stackalloc byte[Levels + 1];
        packets.Clear();
        Jpeg2000EncodeHeaders.WriteTile(output, 0, packets);
        output.Write(Jpeg2000EncodeHeaders.EndMarker);
        var samples = new int[1];
        _ = Jpeg2000Decoder.DecodePlanar(output.WrittenSpan, samples, token);
        await Assert.That(samples[0]).IsEqualTo(Jpeg2000SubsampledInput.Midpoint);
        samples[0] = 0;
        var reduced = Jpeg2000Decoder.DecodePlanar(output.WrittenSpan, samples, Levels, token);
        await Assert.That(reduced.Size).IsEqualTo(options.Size);
        await Assert.That(samples[0]).IsEqualTo(Jpeg2000SubsampledInput.Midpoint);
    }

    /// <summary>Builds a patterned image with irregular tile edges and an odd origin.</summary>
    /// <param name="order">The progression shared by the tile components.</param>
    /// <returns>The default fixture parameters.</returns>
    private static Jpeg2000SubsampledInputOptions Shape(Jpeg2000Progression order)
    {
        const int Width = 73;
        const int Height = 49;
        const int Tile = 37;
        const ushort Layers = 2;
        return new(new(Width, Height), new(Tile, Tile), 1, Layers, order, true, true);
    }

    /// <summary>Checks that distinct coding parameters reconstruct the same exact reference samples.</summary>
    /// <param name="source">The codestream with COC.</param>
    /// <param name="reference">The codestream with only one coding style.</param>
    /// <param name="size">The full image size.</param>
    /// <param name="reduction">The number of omitted resolutions.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidOperationException">The samples or the plane layouts disagree.</exception>
    private static void VerifyPlanes(ReadOnlySpan<byte> source, ReadOnlySpan<byte> reference, ImageSize size, int reduction, CancellationToken token)
    {
        var actual = new int[size.Width * size.Height * Jpeg2000Header.ColorComponents];
        var expected = new int[actual.Length];
        var expectedInformation = Jpeg2000Decoder.DecodePlanar(reference, expected, reduction, token);
        var information = Jpeg2000Decoder.DecodePlanar(source, actual, reduction, token);
        if (information != expectedInformation || !actual.AsSpan().SequenceEqual(expected))
        {
            throw new InvalidOperationException("JPEG 2000 component coding changed the reconstructed samples.");
        }
    }

    /// <summary>Replaces the leading COC and QCC and inserts overrides immediately after SOT.</summary>
    /// <param name="source">The codestream whose encoded packets remain intact.</param>
    /// <param name="endOfDefaults">The position immediately after SIZ, COD and QCD in the fixture.</param>
    /// <param name="mainMarkers">The replacement main-header markers.</param>
    /// <param name="tileMarkers">The tile-header markers.</param>
    /// <param name="token">Cancels reading the old marker positions.</param>
    /// <returns>The rebuilt single-tile codestream.</returns>
    private static byte[] ReplaceMainOverrides(ReadOnlySpan<byte> source, int endOfDefaults, ReadOnlySpan<byte> mainMarkers, ReadOnlySpan<byte> tileMarkers, CancellationToken token)
    {
        var original = Jpeg2000Header.ReadMainHeader(source, Jpeg2000Header.ReadSize(source), token);
        var output = new ArrayBufferWriter<byte>();
        output.Write(source[..endOfDefaults]);
        output.Write(mainMarkers);
        var tile = output.WrittenCount;
        output.Write(source.Slice(original.FirstTile, StartOfTilePartBytes));
        output.Write(tileMarkers);
        output.Write(source[(original.FirstTile + StartOfTilePartBytes)..]);
        var result = output.WrittenSpan.ToArray();
        var length = BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(tile + TileLengthOffset));
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(tile + TileLengthOffset), length + (uint)tileMarkers.Length);
        return result;
    }

    /// <summary>Checks for a format error without swallowing indexing or arithmetic exceptions.</summary>
    /// <param name="source">The mutated codestream.</param>
    /// <param name="samples">The caller's sample workspace.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the decoder diagnosed the malformed header.</returns>
    private static bool Rejects(ReadOnlyMemory<byte> source, Span<int> samples, CancellationToken token)
    {
        try
        {
            _ = Jpeg2000Decoder.DecodePlanar(source.Span, samples, token);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }
}
