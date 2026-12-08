// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Bits;
using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks H.264 I_PCM framing, sample order, cropping, validation and emulation prevention.</summary>
public sealed class H264PulseCodeModulationEncoderTests
{
    /// <summary>The side of one luma macroblock.</summary>
    private const int BlockSide = 16;

    /// <summary>One positive dimension with a partial macroblock after a full one.</summary>
    private const int CroppedSide = 18;

    /// <summary>The lower bound on each generated half dimension.</summary>
    private const int MinimumHalfDimension = 1;

    /// <summary>The upper bound on each generated half dimension.</summary>
    private const int MaximumHalfDimension = 33;

    /// <summary>The integer ratio of the luma and chroma dimensions.</summary>
    private const int ChromaScale = 2;

    /// <summary>The number of generated inputs to check.</summary>
    private const int GeneratedCases = 120;

    /// <summary>The dimension that makes the picture spill into a second slice.</summary>
    private const int SliceTestWidth = 1_552;

    /// <summary>The height of the two-slice test picture.</summary>
    private const int SliceTestHeight = 1_536;

    /// <summary>The Level 5.1 High 10 maximum number of macroblocks per slice.</summary>
    private const uint SecondSliceAddress = 9_216;

    /// <summary>The count of start units in the two-slice test.</summary>
    private const int TwoSliceNetworkAbstractionLayerCount = 4;

    /// <summary>The index of the second slice in the two-slice stream.</summary>
    private const int SecondSliceIndex = 3;

    /// <summary>The byte count sufficient to read the second slice's Exp-Golomb macroblock address.</summary>
    private const int AddressPrefixBytes = 8;

    /// <summary>An even width just beyond the Annex A.3.2 per-dimension budget.</summary>
    private const int TooWide = 8_690;

    /// <summary>An odd luma dimension greater than the minimum.</summary>
    private const int OddSide = 17;

    /// <summary>A valid side by itself that exceeds the Annex A.3.2 picture budget when squared.</summary>
    private const int TooManyBlocksSide = 4_096;

    /// <summary>The CsCheck seed for deterministic generated coverage.</summary>
    private const string Seed = "0000007mYRGG";

    /// <summary>Gets the expected SPS, PPS, slice header and I_PCM type for the one-macroblock test.</summary>
    private static ReadOnlySpan<byte> OneBlockHeader =>
    [
        0x00, 0x00, 0x00, 0x01, 0x67, 0x6E, 0x00, 0x0A, 0xAC, 0xB4, 0xF2,
        0x00, 0x00, 0x00, 0x01, 0x68, 0xCE, 0x3C, 0x80,
        0x00, 0x00, 0x00, 0x01, 0x65, 0xB8, 0x4A, 0x0D, 0x00,
    ];

    /// <summary>Checks the hand-derived Annex B syntax and the order of every raw sample byte.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the check.</returns>
    [Test]
    public async Task Encode_OneMacroblock_MatchesNormativeBytes(CancellationToken cancellationToken)
    {
        var picture = new VideoFrame(BlockSide, BlockSide, 0);
        picture.Y.AsSpan().Fill(0x10);
        picture.U.AsSpan().Fill(0x80);
        picture.V.AsSpan().Fill(0xF0);
        var output = new ArrayBufferWriter<byte>();
        H264PulseCodeModulationEncoder.Encode(picture, output, cancellationToken);
        await Assert.That(MatchesOneBlock(output.WrittenSpan, picture)).IsTrue();
    }

    /// <summary>Checks that all four classes of emulation prevention preserve the cropped samples exactly.</summary>
    /// <param name="cancellationToken">Cancels encoding and comparison.</param>
    /// <returns>A task representing the check.</returns>
    [Test]
    public async Task Encode_CroppedZeroRichPlanes_AgreesWithManagedDecoder(CancellationToken cancellationToken)
    {
        var picture = new VideoFrame(CroppedSide, CroppedSide, 0);
        ReadOnlySpan<byte> pattern = [0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x02, 0x00, 0x00, 0x03, 0x00, 0x00, 0x04];
        for (var index = 0; index < picture.Y.Length; index++)
        {
            picture.Y[index] = pattern[index % pattern.Length];
        }

        var output = new ArrayBufferWriter<byte>();
        H264PulseCodeModulationEncoder.Encode(picture, output, cancellationToken);
        await Assert.That(H264PulseCodeModulationTestDecode.Matches(output.WrittenSpan, picture, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that large pictures split at the High 10 slice limit.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the check.</returns>
    [Test]
    public async Task Encode_LargePicture_WritesSuccessiveSlices(CancellationToken cancellationToken)
    {
        var picture = new VideoFrame(SliceTestWidth, SliceTestHeight, 0);
        picture.Y.AsSpan().Fill(0x10);
        picture.U.AsSpan().Fill(0x80);
        picture.V.AsSpan().Fill(0xF0);
        var output = new ArrayBufferWriter<byte>();
        H264PulseCodeModulationEncoder.Encode(picture, output, cancellationToken);
        var ranges = new List<NalRange>();
        NetworkAbstractionLayerUnits.ListByteStream(output.WrittenSpan, ranges);
        await Assert.That(ranges.Count).IsEqualTo(TwoSliceNetworkAbstractionLayerCount);
        await Assert.That(ReadMacroblockAddress(output.WrittenSpan, ranges[SecondSliceIndex])).IsEqualTo(SecondSliceAddress);
        await Assert.That(H264PulseCodeModulationTestDecode.Matches(output.WrittenSpan, picture, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that geometry and exact channel-length guards run before writing output.</summary>
    /// <param name="width">The invalid or mismatched luma width.</param>
    /// <param name="height">The invalid or mismatched luma height.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the check.</returns>
    [Test]
    [Arguments(1, BlockSide)]
    [Arguments(BlockSide, 0)]
    [Arguments(OddSide, BlockSide)]
    [Arguments(BlockSide, OddSide)]
    [Arguments(TooWide, BlockSide)]
    [Arguments(BlockSide, TooWide)]
    [Arguments(TooManyBlocksSide, TooManyBlocksSide)]
    [Arguments(BlockSide, BlockSide)]
    public async Task Encode_InvalidGeometryOrPlanes_RejectsBeforeWriting(int width, int height, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => H264PulseCodeModulationEncoder.Encode([], [], [], width, height, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that no prefix is appended when cancellation has already been requested.</summary>
    /// <returns>A task representing the check.</returns>
    [Test]
    public async Task Encode_PreCancelled_WritesNothing()
    {
        var picture = new VideoFrame(BlockSide, BlockSide, 0);
        var output = new ArrayBufferWriter<byte>();
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => H264PulseCodeModulationEncoder.Encode(picture, output, token)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks all visible bytes for random dimensions and input sample distributions.</summary>
    /// <param name="cancellationToken">Cancels generated work.</param>
    [Test]
    public void Encode_GeneratedPictures_PreservesAllPlanes(CancellationToken cancellationToken)
    {
        var generator = Gen.Select(
            Gen.Int[MinimumHalfDimension, MaximumHalfDimension],
            Gen.Int[MinimumHalfDimension, MaximumHalfDimension],
            Gen.Int,
            static (width, height, seed) => new GeneratedPicture(width * ChromaScale, height * ChromaScale, seed));
        generator.Sample(input => RoundTrips(input, cancellationToken), seed: Seed, iter: GeneratedCases, threads: 1);
    }

    /// <summary>Compares every field and payload byte against the hand-authored expectation.</summary>
    /// <param name="encoded">The generated stream.</param>
    /// <param name="picture">The input picture.</param>
    /// <returns>Whether all bytes match.</returns>
    private static bool MatchesOneBlock(ReadOnlySpan<byte> encoded, VideoFrame picture)
    {
        var expected = new ArrayBufferWriter<byte>();
        expected.Write(OneBlockHeader);
        expected.Write(picture.Y);
        expected.Write(picture.U);
        expected.Write(picture.V);
        expected.Write([(byte)0x80]);
        return encoded.SequenceEqual(expected.WrittenSpan);
    }

    /// <summary>Reads first_mb_in_slice from the prefix of a slice.</summary>
    /// <param name="data">The encoded Annex B bytes.</param>
    /// <param name="range">The location of the slice NAL unit.</param>
    /// <returns>The first macroblock address in raster order.</returns>
    private static uint ReadMacroblockAddress(ReadOnlySpan<byte> data, NalRange range)
    {
        Span<byte> prefix = stackalloc byte[AddressPrefixBytes];
        var length = NetworkAbstractionLayerUnits.Unescape(data.Slice(range.Offset, AddressPrefixBytes), prefix, 1);
        var reader = new MostSignificantBitReader(prefix[..length]);
        return ExponentialGolomb.ReadUnsigned(ref reader);
    }

    /// <summary>Encodes and decodes one generated picture.</summary>
    /// <param name="input">The dimensions and data seed.</param>
    /// <param name="cancellationToken">Cancels generation, encoding and comparison.</param>
    /// <returns>Whether the samples and dimensions are identical.</returns>
    private static bool RoundTrips(GeneratedPicture input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var picture = new VideoFrame(input.Width, input.Height, 0);
        var random = new SeededRandom(input.Seed);
        random.NextBytes(picture.Y);
        random.NextBytes(picture.U);
        random.NextBytes(picture.V);
        var output = new ArrayBufferWriter<byte>();
        H264PulseCodeModulationEncoder.Encode(picture, output, cancellationToken);
        return H264PulseCodeModulationTestDecode.Matches(output.WrittenSpan, picture, cancellationToken);
    }

    /// <summary>The dimensions and sample seed of a generated picture.</summary>
    /// <param name="Width">The visible luma width.</param>
    /// <param name="Height">The visible luma height.</param>
    /// <param name="Seed">The seed used to fill the three planes.</param>
    private readonly record struct GeneratedPicture(int Width, int Height, int Seed);
}
