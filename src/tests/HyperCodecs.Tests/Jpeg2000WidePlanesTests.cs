// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the 64-bit decoder with tile overrides, empty components and trailing data.</summary>
public sealed class Jpeg2000WidePlanesTests
{
    /// <summary>The side of the larger test image.</summary>
    private const int Side = 21;

    /// <summary>The tile side that covers the tiny odd-origin image.</summary>
    private const int TileSide = 4;

    /// <summary>The number of quality layers of the larger test image.</summary>
    private const ushort Layers = 3;

    /// <summary>The offset of the tile-part length from the start of tile marker.</summary>
    private const int TileLengthOffset = 6;

    /// <summary>The number of components in the sampled fixture.</summary>
    private const int Components = 3;

    /// <summary>The fixture's three component sample spacings.</summary>
    private static readonly Jpeg2000SubsampledInputSampling[] Samplings = [new(1, 1), new(2, 1), new(1, 2)];

    /// <summary>Decodes a stream whose tile-part headers declare progression changes.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_TileOverrides_MatchesTheNarrowDecoder(CancellationToken token)
    {
        var size = new ImageSize(Side, Side);
        var shape = new Jpeg2000SubsampledInputOptions(size, size, 1, Layers, Jpeg2000Progression.LayerResolutionComponentPosition, false, true);
        Jpeg2000ProgressionVolumesVolume[] volumes = [new(0, Components, 0, Components, Layers, Jpeg2000Progression.ComponentPositionResolutionLayer)];
        var source = Jpeg2000SubsampledInput.Build(shape, Samplings, null, new(volumes, true), token);

        await Assert.That(DecodesEqually(source, size, token)).IsTrue();
    }

    /// <summary>Decodes a tile whose chroma components contain no samples.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_EmptyComponents_MatchesTheNarrowDecoder(CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var shape = new Jpeg2000SubsampledInputOptions(size, new(TileSide, TileSide), 1, 1, Jpeg2000Progression.LayerResolutionComponentPosition, true, true);
        var source = Jpeg2000SubsampledInput.Build(shape, Samplings, token);

        await Assert.That(DecodesEqually(source, size, token)).IsTrue();
    }

    /// <summary>Rejects bytes that follow the last packet of a tile.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_TrailingTileData_Throws(CancellationToken token)
    {
        const int Width = 4;
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedCodestream(new byte[Width * Width], new(new(Width, Width), 1, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, writer, token);
        var encoded = writer.WrittenSpan.ToArray();
        var tile = encoded.AsSpan().IndexOf<byte>([0xFF, 0x90]);
        var damaged = new byte[encoded.Length + 1];
        encoded.AsSpan(0, encoded.Length - sizeof(ushort)).CopyTo(damaged);
        encoded.AsSpan(encoded.Length - sizeof(ushort)).CopyTo(damaged.AsSpan(damaged.Length - sizeof(ushort)));
        var length = BinaryPrimitives.ReadUInt32BigEndian(damaged.AsSpan(tile + TileLengthOffset));
        BinaryPrimitives.WriteUInt32BigEndian(damaged.AsSpan(tile + TileLengthOffset), length + 1);
        var destination = new long[Width * Width];

        await Assert.That(() => Jpeg2000Decoder.DecodeWidePlanar(damaged, destination, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the 64-bit and 32-bit decoders agree on every sample.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="size">The image size.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the planes are identical.</returns>
    private static bool DecodesEqually(byte[] source, ImageSize size, CancellationToken token)
    {
        var narrow = new int[size.Width * size.Height * Components];
        var wide = new long[narrow.Length];
        _ = Jpeg2000Decoder.DecodePlanar(source, narrow, token);
        _ = Jpeg2000Decoder.DecodeWidePlanar(source, wide, token);
        return Array.TrueForAll(Enumerable.Range(0, narrow.Length).ToArray(), index => narrow[index] == wide[index]);
    }
}
