// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex J matrix reconstruction before the final clipping and point transforms.</summary>
public sealed class Jpeg2000DecorrelationTests
{
    /// <summary>The MCT marker code.</summary>
    private const ushort ArrayMarker = 0xFF74;

    /// <summary>The MCC marker code.</summary>
    private const ushort CollectionMarker = 0xFF75;

    /// <summary>The component descriptor for unsigned byte samples.</summary>
    private const byte UnsignedByte = 0x07;

    /// <summary>Checks a rectangular, permuted transform through metadata, native planes and packed JPX.</summary>
    /// <param name="fragmented">Whether the array and collection are split across marker segments.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeJpx_RectangularMatrix_ProducesReorderedRedGreenBlue(bool fragmented, CancellationToken token)
    {
        const int Width = 4;
        const int Components = 3;
        const int CodedComponents = 2;
        int[] coded = [-60, -4, 10, 100, 20, 6, -15, 30];
        var size = new ImageSize(Width, 1);
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(coded, size, size, CodedComponents, token);
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(markers, Components, UnsignedByte);
        WriteMatrix(markers, fragmented);
        var codestream = Jpeg2000DecorrelationInput.AddMain(raw, markers.WrittenSpan, false);
        var header = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(header, "colr"u8, [0x01, 0, 1, 0, 0, 0, 0x10]);
        var source = JpxMetadataInput.Wrap(codestream, header.WrittenSpan, [], []);
        var metadata = Jpeg2000Decoder.GetFileMetadata(source, token);
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[Components];
        var information = Jpeg2000Decoder.GetPlanarInformation(source, planes, token);
        Span<int> decoded = stackalloc int[Width * Components];
        var actual = Jpeg2000Decoder.DecodePlanar(source, decoded, token);
        var nativeMatches = decoded.SequenceEqual([0x68, 0x4C, 0x22, 0x7C, 0x00, 0x16, 0x39, 0x66, 0x32, 0x63, 0x66, 0xD7]);
        var image = ImageDecoders.Load(source, token);
        await Assert.That(metadata.Components).IsEqualTo(Components);
        await Assert.That(information).IsEqualTo(actual);
        await Assert.That(nativeMatches).IsTrue();
        await Assert.That(image.Pixels.Span.SequenceEqual<byte>([0x68, 0x00, 0x32, 0xFF, 0x4C, 0x16, 0x63, 0xFF, 0x22, 0x39, 0x66, 0xFF, 0x7C, 0x66, 0xD7, 0xFF])).IsTrue();
    }

    /// <summary>Checks tile array precedence and reverse gamma after the CBD precision and offset.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_TileOffsetAndNonlinearity_AreAppliedInOrder(CancellationToken token)
    {
        const int Width = 4;
        const int TileWidth = 2;
        const int Dark = -4;
        const int Bright = 15;
        var size = new ImageSize(Width, 1);
        var raw = Jpeg2000DecorrelationInput.EncodeSigned([Dark, 0, 0, Bright], size, new(TileWidth, 1), 1, token);
        var main = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(main, 1, UnsignedByte);
        Jpeg2000DecorrelationInput.Write(main, CollectionMarker, [0, 0, 0, 0, 0, .. Jpeg2000DecorrelationInput.IdentityCollection]);
        Jpeg2000DecorrelationInput.Write(main, ArrayMarker, [0, 0, 0x02, 0x02, 0, 0, 0, 0x44]);
        Jpeg2000DecorrelationInput.Write(main, 0xFF76, Jpeg2000NonlinearInput.SquareRoot);
        var first = Jpeg2000DecorrelationInput.AddMain(raw, main.WrittenSpan, true);
        var tile = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.Write(tile, ArrayMarker, [0, 0, 0x0A, 0x02, 0, 0, 0x43, 0x70, 0, 0]);
        var source = Jpeg2000DecorrelationInput.AddTile(first, tile.WrittenSpan, 1);
        Span<long> samples = stackalloc long[Width];
        _ = Jpeg2000Decoder.DecodeWidePlanar(source, samples, token);
        long[] expected = [128, 132, 247, 255];
        await Assert.That(samples.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks a signed and out-of-range offset is clipped only in the reconstructed range.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_Offset_UsesCbdInsteadOfCodedDepth(CancellationToken token)
    {
        const int Width = 2;
        const int Offset = 200_000_000;
        const byte SignedThirtyBits = 0x9D;
        const int Low = -7;
        const int High = 100;
        var size = new ImageSize(Width, 1);
        var raw = Jpeg2000DecorrelationInput.EncodeSigned([Low, High], size, size, 1, token);
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(markers, 1, SignedThirtyBits);
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, [0, 0, 0, 0, 0, .. Jpeg2000DecorrelationInput.IdentityCollection]);
        Span<byte> offset = [0, 0, 0x06, 2, 0, 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(offset[^sizeof(int)..], -Offset);
        Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, offset);
        var source = Jpeg2000DecorrelationInput.AddMain(raw, markers.WrittenSpan, false);
        Span<Jpeg2000ComponentPlane> plane = stackalloc Jpeg2000ComponentPlane[1];
        _ = Jpeg2000Decoder.GetWidePlanarInformation(source, plane, token);
        Span<long> samples = stackalloc long[Width];
        _ = Jpeg2000Decoder.DecodeWidePlanar(source, samples, token);
        var precision = plane[0].Precision;
        var matches = samples.SequenceEqual([Low - Offset, High - Offset]);
        const int Bits = 30;
        await Assert.That(precision).IsEqualTo(new(Bits, true));
        await Assert.That(matches).IsTrue();
    }

    /// <summary>Checks irreversible, multi-level tiles: an identity transform with an even offset equals the Part 1 samples plus that offset.</summary>
    /// <param name="levels">The number of wavelet decompositions.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(3)]
    public async Task DecodePlanar_IrreversibleIdentity_MatchesPartOneSamplesPlusOffset(int levels, CancellationToken token)
    {
        const int Side = 19;
        const int TileSide = 8;
        const int Offset = 0x40;
        const int Stride = 29;
        const float Step = 0.5F;
        var size = new ImageSize(Side, Side);
        int[] coded = [.. Enumerable.Range(0, Side * Side).Select(static value => (sbyte)(value * Stride))];
        var options = Jpeg2000EncodingOptions.Default with { TileSize = new(TileSide, TileSide), DecompositionLevels = levels, QuantizationStep = Step };
        var raw = Jpeg2000DecorrelationInput.EncodeSigned(coded, size, 1, options, token);
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(markers, 1, UnsignedByte);
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, [0, 0, 0, 0, 0, .. Jpeg2000DecorrelationInput.IdentityCollection]);
        Span<byte> offset = [0, 0, 0x06, 0x02, 0, 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(offset[^sizeof(int)..], Offset);
        Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, offset);
        var source = Jpeg2000DecorrelationInput.AddMain(raw, markers.WrittenSpan, false);
        var partOne = new int[Side * Side];
        _ = Jpeg2000Decoder.DecodePlanar(raw, partOne, token);
        var transformed = new int[Side * Side];
        _ = Jpeg2000Decoder.DecodePlanar(source, transformed, token);
        int[] expected = [.. partOne.Select(static value => Math.Clamp(value + Offset, 0, byte.MaxValue))];
        await Assert.That(transformed).IsEquivalentTo(expected);
    }

    /// <summary>Checks the 64-bit route used for coded samples above 24 bits with a multi-level reversible wavelet.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWidePlanar_ThirtyBitCodedIdentity_AddsOffsetExactly(CancellationToken token)
    {
        const int Side = 13;
        const int Levels = 2;
        const int CodedBits = 30;
        const int Offset = 1 << (CodedBits - 1);
        const byte UnsignedThirtyOneBits = 0x1E;
        const long Stride = 40_503_197;
        var size = new ImageSize(Side, Side);
        long[] coded = [.. Enumerable.Range(0, Side * Side).Select(static value => (value * Stride % Offset) - (Offset >> 1))];
        Jpeg2000ComponentPlane[] codedPlane = [new(size, 0, 0, 0, 1, 1, new(CodedBits, true))];
        var options = Jpeg2000EncodingOptions.Default with { TileSize = size, DecompositionLevels = Levels };
        var encoded = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodeWidePlanarCodestream(coded, size, codedPlane, options, encoded, token);
        var markers = new ArrayBufferWriter<byte>();
        Jpeg2000DecorrelationInput.WriteImageDepth(markers, 1, UnsignedThirtyOneBits);
        Jpeg2000DecorrelationInput.Write(markers, CollectionMarker, [0, 0, 0, 0, 0, .. Jpeg2000DecorrelationInput.IdentityCollection]);
        Span<byte> offset = [0, 0, 0x06, 0x02, 0, 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(offset[^sizeof(int)..], Offset);
        Jpeg2000DecorrelationInput.Write(markers, ArrayMarker, offset);
        var source = Jpeg2000DecorrelationInput.AddMain(encoded.WrittenSpan, markers.WrittenSpan, false);
        var decoded = new long[Side * Side];
        _ = Jpeg2000Decoder.DecodeWidePlanar(source, decoded, token);
        long[] expected = [.. coded.Select(static value => value + Offset)];
        await Assert.That(decoded).IsEquivalentTo(expected);
    }

    /// <summary>Writes a 3 by 2 matrix of binary64 elements and its three signed offsets.</summary>
    /// <param name="writer">The marker destination.</param>
    /// <param name="fragmented">Whether to split inside a coefficient and inside the component index lists.</param>
    private static void WriteMatrix(ArrayBufferWriter<byte> writer, bool fragmented)
    {
        const int Split = sizeof(double) + 1;
        const int CollectionSplit = 5;
        ReadOnlySpan<double> values = [0.5, 1, 2, 0, -1, 1];
        Span<byte> matrix = new byte[values.Length * sizeof(double)];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteDoubleBigEndian(matrix[(index * sizeof(double))..], values[index]);
        }

        Jpeg2000DecorrelationInput.Write(writer, ArrayMarker, [0, 0, 0x02, 0x02, 0, 0, 0, 0x64, 0, 0x40, 0, 0x20]);
        var collection = Jpeg2000DecorrelationInput.RectangularCollection;
        if (!fragmented)
        {
            Jpeg2000DecorrelationInput.Write(writer, ArrayMarker, [0, 0, 0x0D, 1, 0, 0, .. matrix]);
            Jpeg2000DecorrelationInput.Write(writer, CollectionMarker, [0, 0, 0, 0, 0, .. collection]);
            return;
        }

        Jpeg2000DecorrelationInput.Write(writer, ArrayMarker, [0, 0, 0x0D, 1, 0, 1, .. matrix[..Split]]);
        Jpeg2000DecorrelationInput.Write(writer, CollectionMarker, [0, 0, 0, 0, 1, .. collection[..CollectionSplit]]);
        Jpeg2000DecorrelationInput.Write(writer, ArrayMarker, [0, 1, 0x0D, 1, .. matrix[Split..]]);
        Jpeg2000DecorrelationInput.Write(writer, CollectionMarker, [0, 1, 0, .. collection[CollectionSplit..]]);
    }
}
