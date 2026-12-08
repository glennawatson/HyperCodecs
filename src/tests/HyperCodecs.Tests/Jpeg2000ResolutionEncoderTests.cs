// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the writer's 5/3 coefficients and multiresolution codestreams.</summary>
public sealed class Jpeg2000ResolutionEncoderTests
{
    /// <summary>The total number of levels supported for a tile.</summary>
    private const int MaximumLevels = Jpeg2000Header.MaximumDecodedLevels;

    /// <summary>Checks the order of the two-dimensional lifting and band packing against Annex F.4.</summary>
    /// <param name="token">Cancels the transform.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decompose_FourSamples_PacksLumaAndDetail(CancellationToken token)
    {
        const int Side = 2;
        short[] samples = [0x00, 0x01, 0x02, 0x03];
        short[] expected = [0x02, 0x01, 0x02, 0x00];
        Jpeg2000Forward53.Decompose(samples, new(Side, Side), 1, token);
        await Assert.That(samples.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks whole-sample symmetry and negative rounding along a single odd-sized axis.</summary>
    /// <param name="vertical">Whether to transform columns rather than rows.</param>
    /// <param name="token">Cancels the transform.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decompose_OddLine_ReflectsBothEnds(bool vertical, CancellationToken token)
    {
        short[] samples = [0x03, -0x07, 0x0C, 0x05, 0];
        short[] expected = [-0x04, 0x08, 0, -0x0E, -1];
        var size = vertical ? new ImageSize(1, samples.Length) : new(samples.Length, 1);
        Jpeg2000Forward53.Decompose(samples, size, 1, token);
        await Assert.That(samples.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that the coarsest block and every detail group have their declared unit quantizers.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task EncodeCodestream_TwoLevels_WritesCodingAndQuantizationTables(CancellationToken token)
    {
        const int Levels = 2;
        const int FlagOffset = 9;
        const int Side = 3;
        ReadOnlySpan<byte> coding = [0xFF, 0x52];
        ReadOnlySpan<byte> quantization = [0xFF, 0x5C, 0x00, 0x0A, 0x40, 0x40, 0x48, 0x48, 0x50, 0x48, 0x48, 0x50];
        var size = new ImageSize(Side, Side);
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeCodestream(new byte[size.RedGreenBlueAlphaByteCount], size, Levels, writer, token);
        var codingStyleDefault = writer.WrittenSpan.IndexOf(coding);
        var quantizer = writer.WrittenSpan.IndexOf(quantization);
        var data = writer.WrittenMemory[codingStyleDefault..];
        await Assert.That(quantizer).IsGreaterThan(codingStyleDefault);
        await Assert.That((int)data.Span[FlagOffset]).IsEqualTo(Levels);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(data.Span[sizeof(ushort)..])).IsEqualTo((ushort)(quantizer - codingStyleDefault - sizeof(ushort)));
    }

    /// <summary>Round-trips independently generated pixels with up to 32 decompositions.</summary>
    /// <param name="jp2">Whether to preserve straight opacity in JP2.</param>
    /// <param name="token">Cancels each generated case.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task Encode_RandomResolutions_RoundTripsWithoutLosingPrecision(bool jp2, CancellationToken token)
    {
        const int MaximumSide = Jpeg2000Encoder.TileSide + 11;
        const int Cases = 96;
        const string Seed = "0N0XIzNsQ0O2";
        var layouts = Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], Gen.Int[1, MaximumLevels], static (width, height, levels) => new Layout(new(width, height), levels));
        var inputs = layouts.SelectMany(static layout => Gen.Byte.Array[layout.Size.RedGreenBlueAlphaByteCount].Select(pixels => new Input(layout, pixels)));
        return inputs.SampleAsync(input => VerifyAsync(input, jp2, token), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks empty detail bands at tiny edges and nonempty detail bands with zero coefficients.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(1, 65)]
    [Arguments(65, 1)]
    [Arguments(65, 65)]
    public Task EncodeJp2_MaximumLevelsWithEmptyBands_PreservesSamples(int width, int height, CancellationToken token)
    {
        const byte Midpoint = 128;
        var size = new ImageSize(width, height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(Midpoint);
        pixels[0] = byte.MaxValue;
        return VerifyAsync(new(new(size, MaximumLevels), pixels), true, token);
    }

    /// <summary>Checks explicit precincts at every level and position cursors across the stack capacity.</summary>
    /// <param name="progression">The position-based packet order.</param>
    /// <param name="token">Cancels coding and decoding.</param>
    /// <returns>The reconstructed component assertion.</returns>
    [Test]
    [Arguments(Jpeg2000Progression.ResolutionPositionComponentLayer)]
    [Arguments(Jpeg2000Progression.PositionComponentResolutionLayer)]
    [Arguments(Jpeg2000Progression.ComponentPositionResolutionLayer)]
    public async Task EncodePackedCodestream_ThirtyTwoLevelsWithPrecincts_PreservesComponents(Jpeg2000Progression progression, CancellationToken token)
    {
        const int Width = 13;
        const int Height = 11;
        const int Channels = 8;
        const int Pixels = Width * Height;
        const int Layers = 2;
        const int TileWidth = 7;
        const int TileHeight = 9;
        const int Precinct = 4;
        const int Seed = 716;
        var size = new ImageSize(Width, Height);
        var samples = new byte[Pixels * Channels];
        new SeededRandom(Seed).NextBytes(samples);
        var options = new Jpeg2000EncodingOptions(MaximumLevels, new(TileWidth, TileHeight), new(Precinct, Precinct), Layers, 0) { Progression = progression };
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(samples, new(size, Channels, Jpeg2000SamplePrecision.ByteBits), options, output, token);
        var reconstructed = new int[samples.Length];
        _ = Jpeg2000Decoder.DecodePlanar(output.WrittenSpan, reconstructed, token);
        var expected = new int[samples.Length];
        for (var channel = 0; channel < Channels; channel++)
        {
            for (var pixel = 0; pixel < Pixels; pixel++)
            {
                expected[(channel * Pixels) + pixel] = samples[(pixel * Channels) + channel];
            }
        }

        await Assert.That(reconstructed.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that PDF recovery retains complete tiles without relaxing the strict reader.</summary>
    /// <param name="cutTile">Whether the physical end cuts through the second tile.</param>
    /// <param name="wrap">Whether the codestream is inside a JPX box.</param>
    /// <param name="token">Cancels coding or row delivery.</param>
    /// <returns>The decoded dimensions and row assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task DecodePlanarRows_PhysicalEnd_KeepsCompleteTilesAndFillsTheRest(bool cutTile, bool wrap, CancellationToken token)
    {
        const int TileSide = 4;
        const int Width = TileSide + TileSide;
        const int Height = TileSide;
        const byte Left = 47;
        const byte Right = 189;
        const byte Neutral = 128;
        var size = new ImageSize(Width, Height);
        var input = new byte[Width * Height];
        for (var y = 0; y < Height; y++)
        {
            input.AsSpan(y * Width, TileSide).Fill(Left);
            input.AsSpan((y * Width) + TileSide, TileSide).Fill(Right);
        }

        var codestream = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(TileSide, TileSide) };
        var layout = new Jpeg2000PackedLayout(size, 1, Jpeg2000SamplePrecision.ByteBits);
        if (wrap)
        {
            Jpeg2000Encoder.EncodePackedJpx(input, layout, options, new(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default), codestream, token);
        }
        else
        {
            Jpeg2000Encoder.EncodePackedCodestream(input, layout, options, codestream, token);
        }

        ReadOnlySpan<byte> startTile = [0xFF, 0x90];
        var first = codestream.WrittenSpan.IndexOf(startTile);
        const int SizeOffset = sizeof(ushort) * 3;
        const int TileHeaderBytes = 14;
        var second = first + BinaryPrimitives.ReadInt32BigEndian(codestream.WrittenSpan[(first + SizeOffset)..]);
        var limit = cutTile ? second + TileHeaderBytes + 1 : codestream.WrittenCount - sizeof(ushort);
        var tail = codestream.WrittenSpan[..limit].ToArray();
        var result = new byte[input.Length];
        Jpeg2000PlanarRowHandler<byte[]> copy = static (scoped Jpeg2000PlanarRow row, scoped ref byte[] target, CancellationToken _) =>
        {
            var index = ((int)row.Row * Width) + (int)row.Plane.Left;
            foreach (var value in row.Samples)
            {
                target[index] = (byte)value;
                index++;
            }
        };
        var actual = Jpeg2000Decoder.DecodePlanarRows(tail, 0, 1, Jpeg2000PdfReadMode.Compatible, copy, ref result, token);
        if (cutTile)
        {
            for (var y = 0; y < Height; y++)
            {
                input.AsSpan((y * Width) + TileSide, TileSide).Fill(Neutral);
            }
        }

        await Assert.That(actual).IsEqualTo(size);
        await Assert.That(result.AsSpan().SequenceEqual(input)).IsTrue();
        await Assert.That(() => Jpeg2000Decoder.DecodePlanarRows(tail, 0, 1, copy, ref result, token)).Throws<InvalidDataException>();
    }

    /// <summary>Preserves a complete quality layer when the next packet is absent or cut inside its body.</summary>
    /// <param name="cutBody">Whether to include an incomplete packet body after the first complete layer.</param>
    /// <param name="partBoundary">Whether the first layer is a complete part with an unknown total part count.</param>
    /// <param name="token">Cancels encoding and row synthesis.</param>
    /// <returns>The exact comparison to a complete single-layer file.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task DecodePlanarRows_PhysicalEnd_RetainsCompletePacketsWithinTheTile(bool cutBody, bool partBoundary, CancellationToken token)
    {
        const int Side = 8;
        const int PatternStep = 17;
        const int TileLength = sizeof(ushort) * 3;
        const int TilePartCount = TileLength + sizeof(uint) + 1;
        const int LayerCount = sizeof(ushort) * 3;
        const int TwoLayers = 2;
        var input = new byte[Side * Side];
        for (var index = 0; index < input.Length; index++)
        {
            input[index] = (byte)(index * PatternStep);
        }

        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { QualityLayers = TwoLayers, PacketMarkers = Jpeg2000PacketMarkers.Start | Jpeg2000PacketMarkers.EndHeader };
        Jpeg2000Encoder.EncodePackedCodestream(input, new(new(Side, Side), 1, Jpeg2000SamplePrecision.ByteBits), options, writer, token);
        var bytes = writer.WrittenSpan;
        ReadOnlySpan<byte> startOfPacket = [0xFF, 0x91];
        var firstPacket = bytes.IndexOf(startOfPacket);
        var secondPacket = firstPacket + 1 + bytes[(firstPacket + 1)..].IndexOf(startOfPacket);
        var reference = new byte[secondPacket + sizeof(ushort)];
        bytes[..secondPacket].CopyTo(reference);
        bytes[^sizeof(ushort)..].CopyTo(reference.AsSpan(secondPacket));
        var codingStyleDefault = reference.AsSpan().IndexOf<byte>([0xFF, 0x52]);
        BinaryPrimitives.WriteUInt16BigEndian(reference.AsSpan(codingStyleDefault + LayerCount), 1);
        var startOfTilePart = reference.AsSpan().IndexOf<byte>([0xFF, 0x90]);
        BinaryPrimitives.WriteInt32BigEndian(reference.AsSpan(startOfTilePart + TileLength), secondPacket - startOfTilePart);
        var expected = new int[input.Length];
        _ = Jpeg2000Decoder.DecodePlanar(reference, expected, token);

        var end = cutBody ? bytes.Length - sizeof(ushort) - 1 : secondPacket;
        var tail = bytes[..end].ToArray();
        if (partBoundary)
        {
            BinaryPrimitives.WriteInt32BigEndian(tail.AsSpan(startOfTilePart + TileLength), secondPacket - startOfTilePart);
            tail[startOfTilePart + TilePartCount] = 0;
        }

        var actual = new int[input.Length];
        Jpeg2000PlanarRowHandler<int[]> copy = static (scoped Jpeg2000PlanarRow row, scoped ref int[] result, CancellationToken _) =>
            row.Samples.CopyTo(result.AsSpan((int)row.Row * Side, Side));
        _ = Jpeg2000Decoder.DecodePlanarRows(tail, 0, 1, Jpeg2000PdfReadMode.Compatible, copy, ref actual, token);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(() => Jpeg2000Decoder.DecodePlanarRows(tail, 0, 1, copy, ref actual, token)).Throws<InvalidDataException>();
        if (!cutBody)
        {
            return;
        }

        tail[secondPacket + Jpeg2000PacketSequence.StartLength - 1] = 0;
        await Assert.That(() => Jpeg2000Decoder.DecodePlanarRows(tail, 0, 1, Jpeg2000PdfReadMode.Compatible, copy, ref actual, token)).Throws<InvalidDataException>();
    }

    /// <summary>Validates the level count before appending either container or codestream bytes.</summary>
    /// <param name="levels">An unsupported number of levels.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(MaximumLevels + 1)]
    public async Task EncodeJp2_InvalidLevels_LeavesOutputUntouched(int levels, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes];
        await Assert.That(() => Jpeg2000Encoder.EncodeJp2(pixels, new(1, 1), levels, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Encodes and independently compares every component of the reconstructed image.</summary>
    /// <param name="input">The source pixels and transform size.</param>
    /// <param name="jp2">Whether to include alpha.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task VerifyAsync(Input input, bool jp2, CancellationToken token)
    {
        var (layout, pixels) = input;
        var writer = new ArrayBufferWriter<byte>();
        if (jp2)
        {
            Jpeg2000Encoder.EncodeJp2(pixels, layout.Size, layout.Levels, writer, token);
        }
        else
        {
            Jpeg2000Encoder.EncodeCodestream(pixels, layout.Size, layout.Levels, writer, token);
            for (var index = ImageSize.PixelBytes - 1; index < pixels.Length; index += ImageSize.PixelBytes)
            {
                pixels[index] = byte.MaxValue;
            }
        }

        var output = new byte[pixels.Length];
        var size = ImageDecoders.Decode(writer.WrittenMemory, output, token);
        await Assert.That(size).IsEqualTo(layout.Size);
        await Assert.That(output.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>The source dimensions and transform depth of one generated case.</summary>
    /// <param name="Size">The raster dimensions.</param>
    /// <param name="Levels">The transform depth.</param>
    private readonly record struct Layout(ImageSize Size, int Levels);

    /// <summary>A generated RGBA raster.</summary>
    /// <param name="Layout">The source layout and depth.</param>
    /// <param name="Pixels">The tightly packed samples.</param>
    private readonly record struct Input(Layout Layout, byte[] Pixels);
}
