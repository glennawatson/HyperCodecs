// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks TIFF bilevel rows before any red-green-blue-alpha expansion.</summary>
public sealed class TiffBilevelImagesTests
{
    /// <summary>Checks random rasters across strip and tile boundaries, both polarities and fill orders.</summary>
    /// <param name="tiled">Whether the source uses tiles.</param>
    /// <param name="packBits">Whether the source uses compressed rows.</param>
    /// <param name="whiteIsZero">Whether the source stores white as zero.</param>
    /// <param name="leastSignificantBitFirst">Whether source samples start in the low bit.</param>
    /// <param name="token">Cancels decoding.</param>
    [Test]
    [Arguments(false, false, false, false)]
    [Arguments(false, false, true, true)]
    [Arguments(false, true, false, false)]
    [Arguments(true, false, true, false)]
    [Arguments(true, false, false, true)]
    [Arguments(true, true, true, false)]
    public void DecodeBilevel_GeneratedSegments_PreservePackedBits(bool tiled, bool packBits, bool whiteIsZero, bool leastSignificantBitFirst, CancellationToken token)
    {
        const int Checks = 64;
        var size = TiffBilevelFixture.Size;
        Gen.Byte.Array[size.BilevelByteCount].Sample(
            samples =>
            {
                ClearPadding(samples, size);
                var encoded = TiffBilevelFixture.Build(samples, tiled, packBits, whiteIsZero, leastSignificantBitFirst);
                var output = new byte[samples.Length + 1];
                output.AsSpan().Fill(byte.MaxValue);
                return size == TiffImages.DecodeBilevel(encoded, 0, output, token) && output[^1] == byte.MaxValue && output.AsSpan(0, samples.Length).SequenceEqual(samples);
            },
            iter: Checks,
            threads: 1);
    }

    /// <summary>Rejects a non-bilevel page, short buffers, overlap and cancellation.</summary>
    /// <param name="token">Cancels TIFF operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeBilevel_InvalidLayoutOrDestination_Throws(CancellationToken token)
    {
        var samples = new byte[TiffBilevelFixture.Size.BilevelByteCount];
        var encoded = TiffBilevelFixture.Build(samples, false, false, true, false);
        var writer = new ArrayBufferWriter<byte>();
        var size = new ImageSize(1, 1);
        TiffImages.Encode(new byte[size.RedGreenBlueAlphaByteCount], size, writer, TiffEncodingCompression.PackBits, token);
        await Assert.That(() => TiffImages.DecodeBilevel(encoded, 0, [], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => TiffImages.DecodeBilevel(encoded, 0, encoded, token)).Throws<ArgumentException>();
        await Assert.That(() => TiffImages.DecodeBilevel(encoded, -1, samples, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => TiffImages.DecodeBilevel(writer.WrittenMemory, 0, samples, token)).Throws<NotSupportedException>();
        await Assert.That(() => TiffImages.DecodeBilevel(encoded, 0, samples, new(canceled: true))).Throws<OperationCanceledException>();
        await Assert.That(static () => new ImageSize(int.MaxValue, int.MaxValue).BilevelByteCount).Throws<InvalidDataException>();
        await Assert.That(static () => new ImageSize(0, 1).BilevelByteCount).Throws<InvalidDataException>();
        await Assert.That(static () => new ImageSize(1, 0).BilevelByteCount).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a strip whose encoded range is in bounds but does not cover its packed rows.</summary>
    /// <param name="token">Cancels TIFF operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeBilevel_ShortDeclaredStrip_Throws(CancellationToken token)
    {
        var samples = new byte[TiffBilevelFixture.Size.BilevelByteCount];
        var encoded = TiffBilevelFixture.Build(samples, false, false, true, false);
        var entry = FindEntry(encoded, TiffTag.StripByteCounts);
        var offset = BinaryPrimitives.ReadInt32LittleEndian(entry[(sizeof(uint) + sizeof(uint))..]);
        BinaryPrimitives.WriteUInt32LittleEndian(encoded.AsSpan(offset), 1);
        await Assert.That(() => TiffImages.DecodeBilevel(encoded, 0, samples, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects oversized stored tile dimensions before allocating scratch, even when the visible image is tiny.</summary>
    /// <param name="token">Cancels TIFF operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeBilevel_OversizedTile_ThrowsBeforeRenting(CancellationToken token)
    {
        const uint HugeWidth = 1U << 30;
        const uint TileHeight = 16;
        var samples = new byte[TiffBilevelFixture.Size.BilevelByteCount];
        var encoded = TiffBilevelFixture.Build(samples, true, true, true, false);
        _ = ClassicTiffFields.WriteEntry(FindEntry(encoded, TiffTag.Width), TiffTag.Width, TiffFieldType.Long, 1, 1);
        _ = ClassicTiffFields.WriteEntry(FindEntry(encoded, TiffTag.Height), TiffTag.Height, TiffFieldType.Long, 1, 1);
        _ = ClassicTiffFields.WriteEntry(FindEntry(encoded, TiffTag.TileWidth), TiffTag.TileWidth, TiffFieldType.Long, 1, HugeWidth);
        _ = ClassicTiffFields.WriteEntry(FindEntry(encoded, TiffTag.TileHeight), TiffTag.TileHeight, TiffFieldType.Long, 1, TileHeight);
        _ = ClassicTiffFields.WriteEntry(FindEntry(encoded, TiffTag.TileOffsets), TiffTag.TileOffsets, TiffFieldType.Long, 1, 1);
        _ = ClassicTiffFields.WriteEntry(FindEntry(encoded, TiffTag.TileByteCounts), TiffTag.TileByteCounts, TiffFieldType.Long, 1, 1);
        await Assert.That(() => TiffImages.DecodeBilevel(encoded, 0, samples, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the shared bit-reversal kernel on a partial vector and two complete vector widths.</summary>
    /// <param name="length">The number of bytes to convert.</param>
    /// <param name="polarity">The exclusive or mask applied to the reversed samples.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(7, (byte)0)]
    [Arguments(19, byte.MaxValue)]
    [Arguments(37, byte.MaxValue)]
    public async Task ReverseBilevelBytes_VectorLengthsAndTails_PreserveBitOrder(int length, byte polarity)
    {
        const byte Input = 0x53;
        const byte Reversed = 0xCA;
        var samples = new byte[length];
        samples.AsSpan().Fill(Input);
        FaxByteOrder.Reverse(samples, samples, polarity);
        await Assert.That(samples.AsSpan().ContainsAnyExcept((byte)(Reversed ^ polarity))).IsFalse();
    }

    /// <summary>Gets a writable entry in a generated little-endian TIFF.</summary>
    /// <param name="source">The fixture to mutate.</param>
    /// <param name="tag">The field to find.</param>
    /// <returns>The matching entry bytes.</returns>
    /// <exception cref="InvalidDataException">The fixture does not contain the expected field.</exception>
    private static Span<byte> FindEntry(Span<byte> source, TiffTag tag)
    {
        var directory = BinaryPrimitives.ReadInt32LittleEndian(source[sizeof(uint)..]);
        var count = BinaryPrimitives.ReadUInt16LittleEndian(source[directory..]);
        var start = directory + sizeof(ushort);
        for (var index = 0; index < count; index++)
        {
            var entry = source.Slice(start + (index * ClassicTiffFields.EntryBytes), ClassicTiffFields.EntryBytes);
            if (BinaryPrimitives.ReadUInt16LittleEndian(entry) == (ushort)tag)
            {
                return entry;
            }
        }

        throw new InvalidDataException($"Missing expected fixture field {tag}.");
    }

    /// <summary>Masks padding bits in the fixture's odd-width rows before comparison.</summary>
    /// <param name="samples">The generated raster.</param>
    /// <param name="size">The fixed fixture dimensions.</param>
    private static void ClearPadding(Span<byte> samples, ImageSize size)
    {
        const byte VisibleBit = 0x80;
        var rowBytes = ImageSize.BilevelRowBytes(size.Width);
        for (var index = rowBytes - 1; index < samples.Length; index += rowBytes)
        {
            samples[index] &= VisibleBit;
        }
    }
}
