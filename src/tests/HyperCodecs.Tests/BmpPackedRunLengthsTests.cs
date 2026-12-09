// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Tests;

/// <summary>Checks native four-bit output at both starting nibble positions.</summary>
public sealed class BmpPackedRunLengthsTests
{
    /// <summary>The minimum number of indices in an absolute command.</summary>
    private const int MinimumLiteralCount = 3;

    /// <summary>The number of cases sampled from the generated layout.</summary>
    private const int Samples = 256;

    /// <summary>The number of bytes from the beginning of the DIB to the first RLE command.</summary>
    private const int PixelOffset = BmpHeader.InformationLength + (sizeof(uint) << BmpHeader.NibbleDepth);

    /// <summary>Checks odd and even absolute lengths at both nibble boundaries against individual sample packing.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    [Test]
    public void DecodeRunLength4_GeneratedAbsolutePackets_PreservesEveryIndex(CancellationToken cancellationToken)
    {
        var inputs = Gen.SelectMany(
            Gen.Int[MinimumLiteralCount, byte.MaxValue],
            static count => Gen.Byte[0, BmpRows.NibbleMask].Array[count]);
        inputs.Sample(
            indices => MatchesReference(indices, 0, cancellationToken) && MatchesReference(indices, 1, cancellationToken),
            iter: Samples,
            threads: 1);
    }

    /// <summary>Builds a one-row DIB and compares its packed bytes with the independently assembled raster.</summary>
    /// <param name="indices">The indices stored in the absolute RLE packet.</param>
    /// <param name="prefixCount">Zero or one leading index to choose the starting nibble.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>True if the raster exactly matches, including the unused nibble.</returns>
    private static bool MatchesReference(byte[] indices, int prefixCount, CancellationToken cancellationToken)
    {
        var width = prefixCount + indices.Length;
        var source = MakeDib(width, indices, prefixCount);
        var image = BmpImages.OpenIndexedDib(source, cancellationToken);
        var output = new byte[image.ByteCount];
        image.Decode(output, cancellationToken);

        var reference = new byte[output.Length];
        if (prefixCount == 1)
        {
            PutIndex(reference, 0, BmpRows.NibbleMask);
        }

        for (var index = 0; index < indices.Length; index++)
        {
            PutIndex(reference, prefixCount + index, indices[index]);
        }

        return image.Size.Width == width && output.AsSpan().SequenceEqual(reference)
            && MatchesDisplay(source, indices, prefixCount, cancellationToken);
    }

    /// <summary>Compares each packed RGB pixel with its original palette entry.</summary>
    /// <param name="source">The encoded RLE4 DIB.</param>
    /// <param name="indices">The visible indices in the absolute packet.</param>
    /// <param name="prefixCount">The number of leading encoded pixels before the packet.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the packed colours are correct.</returns>
    private static bool MatchesDisplay(ReadOnlySpan<byte> source, ReadOnlySpan<byte> indices, int prefixCount, CancellationToken cancellationToken)
    {
        var raster = BmpImages.OpenRasterDib(source, cancellationToken);
        var output = new byte[raster.ByteCount];
        raster.Decode(output, cancellationToken);
        for (var x = 0; x < raster.Size.Width; x++)
        {
            var index = x < prefixCount ? BmpRows.NibbleMask : indices[x - prefixCount];
            var entry = source[(BmpHeader.InformationLength + (index * sizeof(uint)))..];
            var pixel = output.AsSpan(x * PackedRedGreenBlueSamples.PixelBytes);
            if (pixel[0] != entry[PackedRedGreenBlueSamples.PixelBytes - 1] || pixel[1] != entry[1] || pixel[PackedRedGreenBlueSamples.PixelBytes - 1] != entry[0])
            {
                return false;
            }
        }

        return raster.Format == BmpRasterFormat.RedGreenBlue24;
    }

    /// <summary>Writes a literal command with a deliberately nonzero unused nibble and alignment byte.</summary>
    /// <param name="width">The number of pixels in the row.</param>
    /// <param name="indices">The indices stored in the absolute packet.</param>
    /// <param name="prefixCount">Whether to write a leading one-index command.</param>
    /// <returns>The complete DIB.</returns>
    private static byte[] MakeDib(int width, ReadOnlySpan<byte> indices, int prefixCount)
    {
        const int CommandBytes = sizeof(ushort);
        var dataBytes = (indices.Length + 1) / BmpRows.NibblesPerByte;
        var alignedBytes = dataBytes + (dataBytes & 1);
        var literalOffset = PixelOffset + (prefixCount * CommandBytes);
        var source = new byte[literalOffset + CommandBytes + alignedBytes + CommandBytes];
        Convert.FromHexString("2800000000000000010000000100040002000000").CopyTo(source.AsSpan());
        BinaryPrimitives.WriteInt32LittleEndian(source.AsSpan(sizeof(uint)), width);
        const uint ComponentStep = 0x0D050B;
        for (var index = 0; index <= BmpRows.NibbleMask; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(BmpHeader.InformationLength + (index * sizeof(uint))), (uint)index * ComponentStep);
        }

        if (prefixCount == 1)
        {
            source[PixelOffset] = 1;
            source[PixelOffset + 1] = 0xF0;
        }

        source[literalOffset + 1] = (byte)indices.Length;
        var literal = source.AsSpan(literalOffset + CommandBytes, alignedBytes);
        for (var index = 0; index < indices.Length; index++)
        {
            PutIndex(literal, index, indices[index]);
        }

        if ((indices.Length & 1) != 0)
        {
            literal[dataBytes - 1] |= BmpRows.NibbleMask;
        }

        if (dataBytes != alignedBytes)
        {
            literal[^1] = byte.MaxValue;
        }

        source[^1] = 1;
        return source;
    }

    /// <summary>Stores one visible four-bit sample in a fresh packed buffer.</summary>
    /// <param name="row">The packed row.</param>
    /// <param name="x">The sample position.</param>
    /// <param name="value">The sample value.</param>
    private static void PutIndex(Span<byte> row, int x, int value) =>
        row[x / BmpRows.NibblesPerByte] |= (byte)(value << ((1 - (x & 1)) * BmpHeader.NibbleDepth));
}
