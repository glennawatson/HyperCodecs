// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Emf;

namespace HyperCodecs.Tests;

/// <summary>Checks the original EMF record layout and opaque RGB playback.</summary>
public sealed class EmfEncoderTests
{
    /// <summary>Compares the original header, bitmap record, pixels, and EOF against their expected wire values.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_KnownRaster_AppendsOriginalEmfRecords(CancellationToken cancellationToken)
    {
        const int Width = 5;
        const int Height = 2;
        const int FileBytes = 268;
        const int RasterOffset = 208;
        const int RasterBytes = 40;
        const byte ExistingByte = 0xA3;
        const string RedGreenBlueAlpha = "0102030010203040ABBCCD80F0E0D0FF00FF817FFEDCBA0188776642123456AB7161518F40302010";
        const string BlueGreenRedUnused = "0302010030201000CDBCAB00D0E0F00081FF0000BADCFE0066778800563412005161710020304000";
        ReadOnlySpan<uint> expectedPrefix =
        [
            0x01, 0x58, 0, 0, 0x04, 0x01, 0, 0, 0x7F, 0x33, 0x464D4520, 0x10000, 0x10C, 0x03, 1, 0, 0, 0,
            0x3E8, 0x3E8, 0xFE, 0xFE,
            0x51, 0xA0, 0, 0, 0x04, 0x01, 0, 0, 0, 0, 0x05, 0x02, 0x50, 0x28, 0x78, 0x28, 0, 0x00CC0020, 0x05, 0x02,
            0x28, 0x05, 0xFFFFFFFE, 0x00200001, 0, 0x28, 0xF61, 0xF61, 0, 0,
        ];
        ReadOnlySpan<uint> expectedEnd = [0x0E, 0x14, 0, 0x10, 0x14];
        var output = new ArrayBufferWriter<byte>();
        output.GetSpan(1)[0] = ExistingByte;
        output.Advance(1);
        EmfEncoder.Encode(Convert.FromHexString(RedGreenBlueAlpha), new(Width, Height), output, cancellationToken);
        var encoded = output.WrittenMemory[1..];

        var prefixMatches = MatchesWords(encoded.Span[..RasterOffset], expectedPrefix);
        var endMatches = MatchesWords(encoded.Span[(RasterOffset + RasterBytes)..], expectedEnd);
        await Assert.That(output.WrittenSpan[0]).IsEqualTo(ExistingByte);
        await Assert.That(encoded.Length).IsEqualTo(FileBytes);
        await Assert.That(prefixMatches).IsTrue();
        await Assert.That(Convert.ToHexString(encoded.Span.Slice(RasterOffset, RasterBytes))).IsEqualTo(BlueGreenRedUnused);
        await Assert.That(endMatches).IsTrue();
    }

    /// <summary>Verifies that original EMF replay keeps generated RGB and returns opaque alpha.</summary>
    /// <param name="cancellationToken">Cancels sampling, encoding, or playback.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedRedGreenBlueAlpha_ReplaysOpaqueRedGreenBlue(CancellationToken cancellationToken)
    {
        const int Samples = 128;
        const int MaximumWidth = 133;
        const int MaximumHeight = 45;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var rasters = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Raster(size, pixels)));
        await rasters.SampleAsync(raster => AssertRoundtripAsync(raster, cancellationToken), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Verifies that a pixel count mismatch is rejected before a record is appended.</summary>
    /// <param name="extraBytes">The offset from the exact byte count.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(1)]
    public async Task Encode_WrongPixelCount_LeavesDestinationUnchanged(int extraBytes, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes + extraBytes];
        await Assert.That(() => EmfEncoder.Encode(pixels, new(1, 1), output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Verifies that a frame exceeding the signed physical extent is rejected before writing.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PhysicalFrameTooWide_LeavesDestinationUnchanged(CancellationToken cancellationToken)
    {
        const int Width = 85_000_000;
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => EmfEncoder.Encode([], new(Width, 1), output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Verifies that pre-cancelled encoding does not append records.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesDestinationUnchanged()
    {
        var output = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes];
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => EmfEncoder.Encode(pixels, new(1, 1), output, token)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Compares a record segment with its expected sequence of little-endian DWORDs.</summary>
    /// <param name="bytes">The encoded segment.</param>
    /// <param name="expected">The expected values in record order.</param>
    /// <returns>Whether the encoded fields and byte count match.</returns>
    private static bool MatchesWords(ReadOnlySpan<byte> bytes, ReadOnlySpan<uint> expected)
    {
        if (bytes.Length != expected.Length * sizeof(uint))
        {
            return false;
        }

        foreach (var word in expected)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes) != word)
            {
                return false;
            }

            bytes = bytes[sizeof(uint)..];
        }

        return true;
    }

    /// <summary>Checks generated output bounds and compares decoded RGB against the source.</summary>
    /// <param name="raster">The generated source raster.</param>
    /// <param name="cancellationToken">Cancels encoding or playback.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundtripAsync(Raster raster, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        EmfEncoder.Encode(raster.Pixels, raster.Size, output, cancellationToken);
        var replay = new byte[raster.Pixels.Length];
        var size = EmfImages.Decode(output.WrittenSpan, replay, cancellationToken);
        await Assert.That(size).IsEqualTo(raster.Size);
        await Assert.That(MatchesOpaque(raster.Pixels, replay)).IsTrue();
    }

    /// <summary>Checks the preserved RGB bytes and opaque output channel of each pixel.</summary>
    /// <param name="source">The original RGBA8 bytes.</param>
    /// <param name="decoded">The replayed RGBA8 bytes.</param>
    /// <returns>Whether replay matches the specified alpha treatment.</returns>
    private static bool MatchesOpaque(ReadOnlySpan<byte> source, ReadOnlySpan<byte> decoded)
    {
        const int ColorBytes = ImageSize.PixelBytes - 1;
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            if (!source.Slice(offset, ColorBytes).SequenceEqual(decoded.Slice(offset, ColorBytes)) || decoded[offset + ColorBytes] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A generated raster with its dimensions and straight-alpha pixels.</summary>
    /// <param name="Size">The raster dimensions.</param>
    /// <param name="Pixels">The packed RGBA8 source.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
