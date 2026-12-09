// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks TIFF 6.0 extended color and segment layouts against independent reference pixels.</summary>
public sealed class TiffImagesTests
{
    /// <summary>The libtiff-encoded big-endian planar and tiled Deflate page.</summary>
    private const string PlanarDeflate = "image-planar-deflate-tiled.tif";

    /// <summary>The libtiff-encoded tiled CIELAB page.</summary>
    private const string CieLab = "image-cielab-tiled.tif";

    /// <summary>The independent CIELAB conversion may round differently from the D65 matrix.</summary>
    private const int LabTolerance = 2;

    /// <summary>Compares clipped, separately predicted TIFF tiles with libtiff's uncompressed reference pixels.</summary>
    /// <param name="cancellationToken">Cancels reference reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeBigEndianPlanarDeflateTilesMatchesReference(CancellationToken cancellationToken)
    {
        var comparison = await ReadComparison(PlanarDeflate, "image-planar-deflate-reference.png", cancellationToken);
        await Assert.That(comparison.ActualSize).IsEqualTo(comparison.ExpectedSize);
        await Assert.That(comparison.MaximumDifference).IsEqualTo(0);
    }

    /// <summary>Reports an invalid zlib block as malformed TIFF data on both target frameworks.</summary>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeCorruptDeflateTileThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int Offset = 617;
        const byte BitMask = 0x61;
        const int Length = 1024;
        var source = await File.ReadAllBytesAsync(Fixture(PlanarDeflate), cancellationToken);
        var size = TiffImages.GetSize(source, 0, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        source[Offset] ^= BitMask;

        await Assert.That(() => TiffImages.Decode(source.AsMemory(0, Length), 0, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks signed chroma and partial edge tiles against ImageMagick's D65 sRGB conversion.</summary>
    /// <param name="cancellationToken">Cancels reference reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeTiledCieLabMatchesIndependentConversion(CancellationToken cancellationToken)
    {
        // For the reference, libtiff exposes raw octets from a red-green-blue-tagged copy of the TIFF.
        // Convert a* and b* to signed values before ImageMagick's D65 transform. Its TIFF
        // reader subtracts 255 rather than 256 from negative chroma octets.
        var comparison = await ReadComparison(CieLab, "image-cielab-reference.png", cancellationToken);
        await Assert.That(comparison.ActualSize).IsEqualTo(comparison.ExpectedSize);
        await Assert.That(comparison.MaximumDifference).IsLessThanOrEqualTo(LabTolerance);
    }

    /// <summary>Rejects a next-image file directory pointer that returns to its own directory.</summary>
    /// <param name="cancellationToken">Cancels reference reads and page discovery.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPageCountRejectsDirectoryLoop(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture("image-pages.tif"), cancellationToken);
        PointFirstDirectoryAtItself(source, cancellationToken);
        await Assert.That(() => TiffImages.GetPageCount(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a mask's one bits become full opacity, including the short last byte.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeTransparencyMaskPreservesCoverage(CancellationToken cancellationToken)
    {
        // 3 by 1, one uncompressed strip, a mask bit pattern of 101.
        var source = Convert.FromHexString(
            "49492A00080000000700"
            + "000103000100000003000000"
            + "010103000100000001000000"
            + "020103000100000001000000"
            + "030103000100000001000000"
            + "060103000100000004000000"
            + "110104000100000062000000"
            + "170104000100000001000000"
            + "00000000A0");
        var size = TiffImages.GetSize(source, 0, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = TiffImages.Decode(source, 0, output, cancellationToken);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("FFFFFFFFFFFFFF00FFFFFFFF");
    }

    /// <summary>Mutates a real LZW segment without changing the directory or increasing allocation sizes.</summary>
    /// <param name="cancellationToken">Cancels the bounded set of mutations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeSeededLzwMutationsStaysWithinDeclaredPage(CancellationToken cancellationToken)
    {
        const int Seed = 7217;
        const int Trials = 128;
        var source = await File.ReadAllBytesAsync(Fixture("image-lzw-le.tif"), cancellationToken);
        var encoded = FirstSegment(source, cancellationToken);
        var size = TiffImages.GetSize(source, 0, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        var damaged = 0;
        for (var trial = 0; trial < Trials; trial++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = random.Next(encoded.Length);
            var original = encoded.Span[index];
            encoded.Span[index] ^= (byte)(1 << random.Next(TiffSampleLayout.ByteBits));
            try
            {
                var decoded = TiffImages.Decode(source, 0, output, cancellationToken);
                await Assert.That(decoded).IsEqualTo(size);
            }
            catch (InvalidDataException)
            {
                damaged++;
            }
            finally
            {
                encoded.Span[index] = original;
            }
        }

        await Assert.That(damaged).IsGreaterThan(0);
    }

    /// <summary>Reads the independently generated PNG and measures the decoded TIFF's largest difference.</summary>
    /// <param name="tiffName">The input TIFF's file name.</param>
    /// <param name="pngName">The reference PNG's file name.</param>
    /// <param name="cancellationToken">Cancels file reads and decoding.</param>
    /// <returns>The dimensions and maximum channel delta.</returns>
    private static async Task<TiffComparison> ReadComparison(string tiffName, string pngName, CancellationToken cancellationToken)
    {
        var tiff = await File.ReadAllBytesAsync(Fixture(tiffName), cancellationToken);
        var png = await File.ReadAllBytesAsync(Fixture(pngName), cancellationToken);
        var actualSize = TiffImages.GetSize(tiff, 0, cancellationToken);
        var expectedSize = ImageDecoders.GetSize(png, cancellationToken);
        var actual = new byte[actualSize.RedGreenBlueAlphaByteCount];
        var expected = new byte[expectedSize.RedGreenBlueAlphaByteCount];
        _ = TiffImages.Decode(tiff, 0, actual, cancellationToken);
        _ = ImageDecoders.Decode(png, expected, cancellationToken);
        var maximum = 0;
        for (var index = 0; index < Math.Min(actual.Length, expected.Length); index++)
        {
            maximum = Math.Max(maximum, Math.Abs(actual[index] - expected[index]));
        }

        return new(actualSize, expectedSize, maximum);
    }

    /// <summary>Replaces the first next-image file directory offset with the offset of the first directory.</summary>
    /// <param name="source">The encoded classic TIFF to mutate.</param>
    /// <param name="cancellationToken">Cancels access to the first directory.</param>
    private static void PointFirstDirectoryAtItself(Span<byte> source, CancellationToken cancellationToken)
    {
        var directory = TiffDirectoryReader.ReadPage(source, 0, cancellationToken);
        var header = directory.Header;
        var nextOffset = directory.EntriesOffset + (directory.EntryCount * header.EntrySize);
        if (header.LittleEndian)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(source[nextOffset..], (uint)header.FirstDirectoryOffset);
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(source[nextOffset..], (uint)header.FirstDirectoryOffset);
        }
    }

    /// <summary>Finds the first encoded segment and returns it as writable memory for mutations.</summary>
    /// <param name="source">The TIFF to mutate.</param>
    /// <param name="cancellationToken">Cancels directory parsing.</param>
    /// <returns>The first coded segment.</returns>
    /// <exception cref="InvalidDataException">The coded segment lies outside the input.</exception>
    private static Memory<byte> FirstSegment(Memory<byte> source, CancellationToken cancellationToken)
    {
        var layout = TiffPageLayout.Read(source.Span, 0, cancellationToken);
        return source[layout.GetEncodedSegmentRange(source.Length, 0, 0)];
    }

    /// <summary>Locates a fixture alongside the test assembly.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The path to the fixture.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>The decoded image sizes and largest red-green-blue-alpha sample difference.</summary>
    /// <param name="ActualSize">The decoded TIFF dimensions.</param>
    /// <param name="ExpectedSize">The reference dimensions.</param>
    /// <param name="MaximumDifference">The largest absolute channel difference.</param>
    private readonly record struct TiffComparison(ImageSize ActualSize, ImageSize ExpectedSize, int MaximumDifference);
}
