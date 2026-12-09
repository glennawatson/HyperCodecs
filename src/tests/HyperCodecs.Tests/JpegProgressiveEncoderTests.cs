// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using static HyperCodecs.Tests.JpegRestartEncoderTests;
using static HyperCodecs.Tests.JpegSamplingTests;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex G scan structure and final coefficients for the progressive writer.</summary>
public sealed class JpegProgressiveEncoderTests
{
    /// <summary>The quality used in the round trips.</summary>
    private const int Quality = 75;

    /// <summary>Checks all packed layouts with fixed or optimized tables and with or without restarts.</summary>
    /// <param name="profile">The input pixel packing and sampling.</param>
    /// <param name="optimized">Whether to build per-image Huffman tables.</param>
    /// <param name="interval">The restart interval for each scan.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the round trip.</returns>
    [Test]
    [Arguments("gray", false, 1)]
    [Arguments("gray", true, 0)]
    [Arguments("rgbx", false, 0)]
    [Arguments("rgb24", true, 1)]
    [Arguments("bgra", false, 3)]
    [Arguments("bgra", true, 0)]
    [Arguments("cmyk", false, 1)]
    [Arguments("ycck", true, 2)]
    public async Task Encode_ProgressiveLayout_PreservesFinalPixels(string profile, bool optimized, int interval, CancellationToken cancellationToken)
    {
        const int Width = 37;
        const int Height = 19;
        var input = new ProgressiveCase(new(Width, Height), optimized, interval);
        await Assert.That(MatchesBaseline(profile, input, cancellationToken)).IsTrue();
    }

    /// <summary>Checks complete refinement across packed layouts, point transforms and restart schedules.</summary>
    /// <param name="profile">The packed source layout.</param>
    /// <param name="bits">The number of low-order bits initially omitted.</param>
    /// <param name="optimized">Whether to use image-specific tables.</param>
    /// <param name="interval">The scan restart interval.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the round trip.</returns>
    [Test]
    [Arguments("gray", 1, false, 1)]
    [Arguments("gray", 13, true, 0)]
    [Arguments("rgbx", 2, true, 0)]
    [Arguments("rgb24", 2, true, 1)]
    [Arguments("bgra", 3, false, 3)]
    [Arguments("bgra", 2, true, 0)]
    [Arguments("cmyk", 1, false, 1)]
    [Arguments("ycck", 3, true, 2)]
    public async Task Encode_SuccessiveApproximation_PreservesFinalPixels(string profile, int bits, bool optimized, int interval, CancellationToken cancellationToken)
    {
        const int Width = 137;
        const int Height = 113;
        var input = new ProgressiveCase(new(Width, Height), optimized, interval) { RefinementBits = bits };
        await Assert.That(MatchesBaseline(profile, input, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that invalid refinement options fail before the writer is touched.</summary>
    /// <param name="progressive">Whether progressive encoding is enabled.</param>
    /// <param name="bits">The invalid refinement setting.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the validation.</returns>
    [Test]
    [Arguments(true, -1)]
    [Arguments(true, JpegDiscreteCosineTransformSpectral.ApproximationLimit + 1)]
    [Arguments(false, 1)]
    public async Task Encode_InvalidRefinementOption_LeavesWriterUntouched(bool progressive, int bits, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        var options = new JpegEncodingOptions(Quality, 0) { Progressive = progressive, SuccessiveApproximationBits = bits };
        await Assert.That(() => JpegEncoder.EncodeGray([0], new(1, 1), options, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks different restart counts in interleaved average and non-interleaved luma scans.</summary>
    /// <param name="bits">The number of refinement passes to add to the initial scans.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the header checks.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(2)]
    public async Task Encode420_SpectralScans_UseTheirOwnMinimumCodedUnitGrid(int bits, CancellationToken cancellationToken)
    {
        const int Width = 33;
        const int Height = 19;
        const int Interval = 2;
        ImageSize size = new(Width, Height);
        var output = new ArrayBufferWriter<byte>();
        Encode("bgra", RandomPixels(size, "bgra"), size, new(Quality, Interval) { Progressive = true, SuccessiveApproximationBits = bits }, output, cancellationToken);
        await Assert.That(CheckScanStructure(output.WrittenSpan, bits)).IsTrue();
    }

    /// <summary>Checks a frame that needs one rented coefficient page rather than stack storage.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the round trip.</returns>
    [Test]
    public async Task Encode420_SingleRentedPage_PreservesFinalPixels(CancellationToken cancellationToken)
    {
        const int Width = 137;
        const int Height = 113;
        const int Interval = 3;
        var input = new ProgressiveCase(new(Width, Height), true, Interval);
        await Assert.That(MatchesBaseline("bgra", input, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that long EOB runs split at 32,767 blocks and that page boundaries do not end a run.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the round trip.</returns>
    [Test]
    public async Task EncodeGray_LongFlatImage_PreservesPixelsAcrossCoefficientPages(CancellationToken cancellationToken)
    {
        const int Width = 4_100;
        const int Height = 2_050;
        const byte Sample = 0x71;
        const byte LastSample = 0x91;
        const int LastBlockRow = 2_048;
        const int Limit = Width * Height;
        ImageSize size = new(Width, Height);
        var pixels = new byte[Limit];
        pixels.AsSpan().Fill(Sample);
        pixels.AsSpan(LastBlockRow * Width).Fill(LastSample);
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.EncodeGray(pixels, size, new JpegEncodingOptions(Quality, 0) { Progressive = true, OptimizeHuffman = true }, output, cancellationToken);
        var restored = new byte[size.RedGreenBlueAlphaByteCount];
        var result = ImageDecoders.Decode(output.WrittenMemory, restored, cancellationToken);
        await Assert.That(result).IsEqualTo(size);
        await Assert.That(restored[0]).IsEqualTo(Sample);
        await Assert.That(restored[^ImageSize.PixelBytes]).IsEqualTo(LastSample);
    }

    /// <summary>Checks that a nonzero coefficient at the band end does not add an end-of-band symbol.</summary>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>A task representing the symbol checks.</returns>
    [Test]
    public async Task Scan_LastCoefficientIsNonzero_DoesNotEmitEndOfBlock(CancellationToken cancellationToken)
    {
        const int Block = JpegDiscreteCosineTransformOrder.Coefficients;
        const int LumaDetailStart = JpegEncoderTables.TablePairs * JpegEncoderTables.Alphabet;
        const int ZeroRunLength = 0xF0;
        const uint ZeroRunSymbols = 3;
        const int NineZerosAndOneBit = 0x91;
        Span<short> block = stackalloc short[Block];
        block.Clear();
        block[^1] = -1;
        var source = new JpegProgressiveBuffer(block, [], new(1, 1, Block, 1));
        Span<uint> frequencies = stackalloc uint[JpegEncoderTables.HuffmanEntries];
        frequencies.Clear();
        var sink = new JpegHuffmanFrequencySink(frequencies);
        JpegProgressiveDetail.Scan(ref sink, source, new(1, 1, 1, 1, 0, 0), new(JpegEncoderBand.HighDetail, 0, 1), cancellationToken);
        var endOfBlock = frequencies[LumaDetailStart];
        var zeroRuns = frequencies[LumaDetailStart + ZeroRunLength];
        var finalValue = frequencies[LumaDetailStart + NineZerosAndOneBit];
        await Assert.That(endOfBlock).IsEqualTo(0U);
        await Assert.That(zeroRuns).IsEqualTo(ZeroRunSymbols);
        await Assert.That(finalValue).IsEqualTo(1U);
    }

    /// <summary>Exercises short, odd-sized, and aligned 4:2:0 rasters across restart schedules and table choices.</summary>
    /// <param name="cancellationToken">Cancels generation and processing.</param>
    [Test]
    public void Encode420_GeneratedDimensionsAndIntervals_MatchSequentialPixels(CancellationToken cancellationToken)
    {
        const int MaximumEdge = 65;
        const int MaximumInterval = 17;
        const int Cases = 96;
        const string Seed = "0000007mYRGG";
        Gen.Select(
                Gen.Int[1, MaximumEdge],
                Gen.Int[1, MaximumEdge],
                Gen.Bool,
                Gen.Int[0, MaximumInterval],
                static (width, height, optimized, interval) => new ProgressiveCase(new(width, height), optimized, interval))
            .Sample(input => MatchesBaseline("bgra", input, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Exercises generated refinement points on odd-sized chroma grids with independent restart intervals.</summary>
    /// <param name="cancellationToken">Cancels generation and encoding.</param>
    [Test]
    public void Encode420_GeneratedRefinementPoints_MatchSequentialPixels(CancellationToken cancellationToken)
    {
        const int MaximumEdge = 73;
        const int MaximumInterval = 19;
        const int Cases = 96;
        const string Seed = "0000007mYRGG";
        Gen.Select(
                Gen.Int[1, MaximumEdge],
                Gen.Int[1, MaximumEdge],
                Gen.Int[1, JpegDiscreteCosineTransformSpectral.ApproximationLimit],
                Gen.Int[0, MaximumInterval],
                static (width, height, bits, interval) => new ProgressiveCase(new(width, height), (bits & 1) == 0, interval) { RefinementBits = bits })
            .Sample(input => MatchesBaseline("bgra", input, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Encodes the same source with either scan layout and compares the completed images.</summary>
    /// <param name="profile">The packed pixel entry point.</param>
    /// <param name="input">The dimensions and entropy options.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>Whether both processes produce identical decoded pixels.</returns>
    private static bool MatchesBaseline(string profile, ProgressiveCase input, CancellationToken cancellationToken)
    {
        var (size, optimized, interval) = input;
        var source = RandomPixels(size, profile);
        var options = new JpegEncodingOptions(Quality, interval) { OptimizeHuffman = optimized };
        var baseline = new ArrayBufferWriter<byte>();
        var progressive = new ArrayBufferWriter<byte>();
        Encode(profile, source, size, options, baseline, cancellationToken);
        Encode(profile, source, size, options with { Progressive = true, SuccessiveApproximationBits = input.RefinementBits }, progressive, cancellationToken);
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        var actual = new byte[expected.Length];
        _ = ImageDecoders.Decode(baseline.WrittenMemory, expected, cancellationToken);
        return !GetSegment(progressive.WrittenSpan, JpegMarker.StartOfFrame2).IsEmpty
            && ImageDecoders.Decode(progressive.WrittenMemory, actual, cancellationToken) == size
            && actual.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Checks each SOS header, interval count and the final marker for the odd-size 4:2:0 case.</summary>
    /// <param name="jpeg">The complete JPEG file.</param>
    /// <param name="bits">The number of deferred low-order coefficient bits.</param>
    /// <returns>Whether each pass uses the correct spectral ranges and restart counts.</returns>
    private static bool CheckScanStructure(ReadOnlySpan<byte> jpeg, int bits)
    {
        const int BandBytes = 3;
        const int ScansPerPass = 7;
        var remaining = jpeg[sizeof(ushort)..];
        var marker = JpegHeader.ReadMarker(ref remaining);
        while (marker != JpegMarker.StartOfScan)
        {
            _ = JpegHeader.ReadSegment(ref remaining);
            marker = JpegHeader.ReadMarker(ref remaining);
        }

        ReadOnlySpan<byte> count = [3, 1, 1, 1, 1, 1, 1];
        ReadOnlySpan<byte> first = [0, 1, 1, 1, 6, 6, 6];
        ReadOnlySpan<byte> last = [0, 5, 5, 5, 63, 63, 63];
        ReadOnlySpan<int> restarts = [2, 7, 2, 2, 7, 2, 2];
        var scans = (bits + 1) * ScansPerPass;
        for (var scan = 0; scan < scans; scan++)
        {
            var pass = Math.DivRem(scan, ScansPerPass, out var band);
            var approximation = ExpectedApproximation(bits, pass);
            var header = JpegHeader.ReadSegment(ref remaining);
            if (header[0] != count[band] || header[^BandBytes] != first[band] || header[^(BandBytes - 1)] != last[band] || header[^1] != approximation)
            {
                return false;
            }

            if (!SkipEntropy(ref remaining, restarts[band]))
            {
                return false;
            }

            marker = JpegHeader.ReadMarker(ref remaining);
            if (marker != (scan == scans - 1 ? JpegMarker.EndOfImage : JpegMarker.StartOfScan))
            {
                return false;
            }
        }

        return remaining.IsEmpty;
    }

    /// <summary>Gets the expected SOS approximation byte for a pass.</summary>
    /// <param name="bits">The number of low bits deferred by the initial scans.</param>
    /// <param name="pass">Zero for the initial scans, otherwise the index of the bit being refined.</param>
    /// <returns>The expected high and low approximation nibbles.</returns>
    private static int ExpectedApproximation(int bits, int pass)
    {
        var low = bits - pass;
        return ((pass == 0 ? 0 : low + 1) << JpegHeader.NibbleBits) | low;
    }

    /// <summary>Finds the next scan or image boundary while validating the intervening restart markers.</summary>
    /// <param name="data">The scan payload, advanced to its ending marker.</param>
    /// <param name="expected">The expected number of restart markers.</param>
    /// <returns>Whether the count and modulo-eight sequence match.</returns>
    private static bool SkipEntropy(ref ReadOnlySpan<byte> data, int expected)
    {
        const int RestartMask = JpegMarker.DefineRestart7 - JpegMarker.DefineRestart0;
        var count = 0;
        while (data.Length >= sizeof(ushort) && data[..^1].IndexOf(byte.MaxValue) is >= 0 and var offset)
        {
            var marker = (JpegMarker)data[offset + 1];
            if (marker is JpegMarker.StartOfScan or JpegMarker.EndOfImage)
            {
                data = data[offset..];
                return count == expected;
            }

            data = data[(offset + sizeof(ushort))..];
            if (marker == 0)
            {
                continue;
            }

            if (marker != JpegMarker.DefineRestart0 + (count & RestartMask))
            {
                return false;
            }

            count++;
        }

        return false;
    }

    /// <summary>A JPEG input's dimensions and entropy options.</summary>
    /// <param name="Size">The dimensions before block padding.</param>
    /// <param name="Optimized">Whether to optimize Huffman tables.</param>
    /// <param name="Interval">The restart interval in scan units.</param>
    private readonly record struct ProgressiveCase(ImageSize Size, bool Optimized, int Interval)
    {
        /// <summary>Gets the number of low bits initially omitted from each band.</summary>
        internal int RefinementBits { get; init; }
    }
}
