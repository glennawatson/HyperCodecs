// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies independently assembled T.814 codewords through the public image and native-plane APIs.</summary>
public sealed class Jpeg2000HighThroughputDecoderTests
{
    /// <summary>The width of the two-sample scan with one cleanup coefficient and one SigProp candidate.</summary>
    private const int BlockWidth = Jpeg2000HighThroughputLayerInput.Width;

    /// <summary>The cleanup bit-plane when a refinement pass follows.</summary>
    private const int RefinedPlane = 2;

    /// <summary>The signed sample bias for the test's unsigned eight-bit codestreams.</summary>
    private const byte Midpoint = 128;

    /// <summary>Checks that cleanup, SigProp and MagRef use their own bits before adding the output level shift.</summary>
    /// <param name="passes">The number of passes in the packet.</param>
    /// <param name="expectedFirst">The expected first output byte.</param>
    /// <param name="expectedSecond">The expected propagated sample.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 129, 128)]
    [Arguments(2, 130, 127)]
    [Arguments(3, 131, 127)]
    public async Task DecodePlanar_SingleHtSet_RestoresTheIncludedPasses(int passes, int expectedFirst, int expectedSecond, CancellationToken token)
    {
        var source = Create(0, 0x03, passes);
        var samples = new int[BlockWidth];
        var information = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(information.Size).IsEqualTo(new(BlockWidth, 1));
        await Assert.That(samples[0]).IsEqualTo(expectedFirst);
        await Assert.That(samples[1]).IsEqualTo(expectedSecond);
    }

    /// <summary>Checks that Maxshift removes ROI refinement bits without altering a background coefficient in the same block.</summary>
    /// <param name="refined">Whether the region sample is refined and the background sample becomes significant.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The exact sample assertions.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodePlanar_HtMaxshift_SeparatesRegionAndBackground(bool refined, CancellationToken token)
    {
        var cleanup = new Jpeg2000HighThroughputLayerInputSegment(1, [0, 0x62, 0]);
        Jpeg2000HighThroughputLayerInputSegment[] segments = refined ? [cleanup, new(Jpeg2000HighThroughputCoding.PassesPerSet - 1, [0x03])] : [cleanup];
        var source = Jpeg2000HighThroughputLayerInput.CreateLayered([new(segments)], 1, false);
        var cap = source.AsSpan().IndexOf<byte>([0xFF, 0x50]);
        const int CapFlags = sizeof(uint) + sizeof(uint);
        source[cap + CapFlags] = 0x10;
        var tile = source.AsSpan().IndexOf<byte>([0xFF, 0x90]);
        var writer = new ArrayBufferWriter<byte>();
        writer.Write(source.AsSpan(0, tile));
        writer.Write<byte>([0xFF, 0x5E, 0, 0x05, 0, 0, 1]);
        writer.Write(source.AsSpan(tile));
        var samples = new int[BlockWidth];
        _ = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, samples, token);
        await Assert.That(samples[0]).IsEqualTo(Midpoint + 1);
        await Assert.That(samples[1]).IsEqualTo(refined ? Midpoint - 1 : (int)Midpoint);
        await Assert.That(MatchesWide(writer.WrittenSpan, samples, token)).IsTrue();
    }

    /// <summary>Checks that the same mixed tile style can carry either a Part 1 block or an high throughput set.</summary>
    /// <param name="highThroughput">Whether the first nonempty contribution is signalled as high throughput.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The exact native samples.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodePlanar_MixedStyle_SelectsTheBlockCoderFromTheLength(bool highThroughput, CancellationToken token)
    {
        const int Bright = 131;
        const int Dark = 127;
        var expected = new int[] { Bright, Dark };
        var encoded = new ArrayBufferWriter<byte>();
        Span<byte> header = stackalloc byte[sizeof(ulong) + sizeof(ulong)];
        scoped ReadOnlySpan<byte> packet;
        if (highThroughput)
        {
            packet = header[..WritePacket(header, 0, 0x03, Jpeg2000HighThroughputCoding.PassesPerSet, Jpeg2000Packet.InitialLengthBits + 1)];
        }
        else
        {
            Jpeg2000Encoder.EncodePackedCodestream([Bright, Dark], new(new(BlockWidth, 1), 1, Jpeg2000SamplePrecision.ByteBits), Jpeg2000EncodingOptions.Default, encoded, token);
            var fixture = Jpeg2000SingleBlockFixture.Read(encoded.WrittenSpan, token);
            packet = encoded.WrittenSpan[fixture.PacketStart..^sizeof(ushort)];
        }

        var source = Jpeg2000HighThroughputLayerInput.CreateCodestream(packet, 1, false);
        const int CapFlags = sizeof(uint) + sizeof(uint);
        const int CodingStyleDefaultStyle = 12;
        source[source.AsSpan().IndexOf<byte>([0xFF, 0x50]) + CapFlags] = 0xC0;
        source[source.AsSpan().IndexOf<byte>([0xFF, 0x52]) + CodingStyleDefaultStyle] = (byte)(Jpeg2000HighThroughputCoding.Style | Jpeg2000HighThroughputCoding.MixedStyle);
        if (!highThroughput)
        {
            var quantizer = source.AsSpan().IndexOf<byte>([0xFF, 0x5C]) + sizeof(uint);
            Jpeg2000EncodeQuantization.WriteReversible(source.AsSpan(quantizer), Jpeg2000SamplePrecision.ByteBits, 0);
        }

        var samples = new int[BlockWidth];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(MatchesWide(source, samples, token)).IsTrue();
    }

    /// <summary>Checks that a JPH file selects the same managed codec as its contained codestream.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_JphFile_ResolvesTheNativeCodestreamAndGrayscale(CancellationToken token)
    {
        const int Major = 20;
        const int Compatible = Major + (2 * sizeof(uint));
        var size = new ImageSize(BlockWidth, 1);
        var source = Create(0, 0x03, Jpeg2000HighThroughputCoding.PassesPerSet);
        var writer = new ArrayBufferWriter<byte>();
        Span<Jpeg2000ComponentPlane> planes = [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))];
        Jpeg2000FileHeader.Write(writer, size, planes, new(new(Jpeg2000ColorSpace.Grayscale, Jpeg2000AlphaAssociation.None, default), false), reversible: true, token);
        writer.Write(source);
        var file = writer.WrittenSpan.ToArray();
        "jph "u8.CopyTo(file.AsSpan(Major));
        "jph "u8.CopyTo(file.AsSpan(Compatible));
        var metadata = Jpeg2000Decoder.GetFileMetadata(file, token);
        var actual = new byte[size.RedGreenBlueAlphaByteCount];
        var matches = metadata.IsJph && metadata.Codestream.SequenceEqual(source) && ImageDecoders.Decode(file, actual, token) == size;
        await Assert.That(matches && actual.AsSpan().SequenceEqual<byte>([0x83, 0x83, 0x83, byte.MaxValue, 0x7F, 0x7F, 0x7F, byte.MaxValue])).IsTrue();
    }

    /// <summary>Checks generated sign, significance and refinement codes against an independent interpretation of the two samples.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_GeneratedSignAndRefinement_UsesBoundedBits(CancellationToken token)
    {
        const byte RefinementMask = 0x7F;
        const int Cases = 128;
        var cases = Gen.Select(Gen.Bool, Gen.Byte[0, RefinementMask], Gen.Bool, static (negative, bits, magnitude) => new Case(negative, bits, magnitude));
        cases.Sample(input => Matches(input, token), iter: Cases, threads: 1);
        await Assert.That(token.IsCancellationRequested).IsFalse();
    }

    /// <summary>Rejects a broken suffix length, reserved capability or missing Part 15 indicator.</summary>
    /// <param name="fault">The deliberately damaged segment field.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task DecodePlanar_InvalidHtDeclarationsOrSuffix_RejectsTheCodestream(int fault, CancellationToken token)
    {
        const int SizeProfile = 6;
        const int CapabilityFlags = 53;
        const int FinalSuffixByte = 3;
        var source = Create(0, 0, 1);
        switch (fault)
        {
            case 0:
                {
                    source[SizeProfile] = 0;
                    break;
                }

            case 1:
                {
                    source[CapabilityFlags] = 1;
                    break;
                }

            case RefinedPlane:
                {
                    source[^FinalSuffixByte] = byte.MaxValue;
                    break;
                }

            default:
                {
                    const int CleanupPrefix = 5;
                    source[^CleanupPrefix] = byte.MaxValue;
                    source[^(CleanupPrefix - 1)] = byte.MaxValue;
                    break;
                }
        }

        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(source, new int[BlockWidth], token)).Throws<InvalidDataException>();
    }

    /// <summary>Restores the plane after all placeholders whether they share the cleanup packet or precede it.</summary>
    /// <param name="separate">Whether the empty contribution is in an earlier layer.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodePlanar_PlaceholderPasses_ShiftsFromTheFirstCleanup(bool separate, CancellationToken token)
    {
        const int Placeholders = Jpeg2000HighThroughputCoding.PassesPerSet;
        var codeword = new byte[] { 0, 0x62, 0 };
        Jpeg2000HighThroughputLayerInputLayer[] layers = separate
            ? [new([new(Placeholders, [])]), new([new(1, codeword)])]
            : [new([new(Placeholders + 1, codeword)])];
        var source = Jpeg2000HighThroughputLayerInput.CreateLayered(layers, RefinedPlane, false);
        var samples = new int[BlockWidth];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.AsSpan().SequenceEqual([Midpoint + 1, (int)Midpoint])).IsTrue();
    }

    /// <summary>Checks arbitrary layer boundaries within two leading placeholder sets.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_GeneratedPlaceholderSplits_UsesTheSameCleanupPlane(CancellationToken token)
    {
        const int Placeholders = Jpeg2000HighThroughputCoding.PassesPerSet * RefinedPlane;
        const int Cases = 96;
        Gen.Select(Gen.Int[1, Placeholders], Gen.Bool, static (initial, negative) => new PlaceholderCase(initial, negative))
            .Sample(input => MatchesPlaceholder(input, token), iter: Cases, threads: 1);
        await Assert.That(token.IsCancellationRequested).IsFalse();
    }

    /// <summary>Reads placeholder-only packets that end between the three passes of an empty set.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_ThreePlaceholderPackets_StartsTheCleanupAtTheNextSet(CancellationToken token)
    {
        var placeholder = new Jpeg2000HighThroughputLayerInputLayer([new(1, [])]);
        var cleanup = new Jpeg2000HighThroughputLayerInputLayer([new(1, [0, 0x62, 0])]);
        var source = Jpeg2000HighThroughputLayerInput.CreateLayered([placeholder, placeholder, placeholder, cleanup], RefinedPlane, false);
        var samples = new int[BlockWidth];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.AsSpan().SequenceEqual([Midpoint + 1, (int)Midpoint])).IsTrue();
    }

    /// <summary>Checks that a codestream with no available cleanup renders only the unsigned level shift.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_TruncatedBeforeCleanup_LeavesTheBlockAtItsMidpoint(CancellationToken token)
    {
        var placeholder = new Jpeg2000HighThroughputLayerInputLayer([new(Jpeg2000HighThroughputCoding.PassesPerSet, [])]);
        var source = Jpeg2000HighThroughputLayerInput.CreateLayered([placeholder], RefinedPlane, false);
        int[] samples = [-1, -1];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.AsSpan().SequenceEqual([(int)Midpoint, Midpoint])).IsTrue();
    }

    /// <summary>Uses the latest real cleanup even when a later declared set is empty.</summary>
    /// <param name="samePacket">Whether the second and empty third sets share a packet.</param>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodePlanar_MultipleHtSets_RestoresTheLastNonemptySet(bool samePacket, CancellationToken token)
    {
        const int Planes = 3;
        var first = new Jpeg2000HighThroughputLayerInputLayer([new(1, [0, 0x62, 0]), new(RefinedPlane, [])]);
        var cleanup = new Jpeg2000HighThroughputLayerInputSegment(1, [1, 0x62, 0]);
        var refinement = new Jpeg2000HighThroughputLayerInputSegment(RefinedPlane, [0x03]);
        var empty = new Jpeg2000HighThroughputLayerInputSegment(1, []);
        Jpeg2000HighThroughputLayerInputLayer[] layers = samePacket
            ? [first, new([cleanup, refinement, empty])]
            : [first, new([cleanup, refinement]), new([empty])];
        var source = Jpeg2000HighThroughputLayerInput.CreateLayered(layers, Planes, true);
        var samples = new int[BlockWidth];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.AsSpan().SequenceEqual([(int)Midpoint - Planes, Midpoint - 1])).IsTrue();
    }

    /// <summary>Combines separated SigProp and MagRef byte ranges before reading the backwards stream.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_RefinementAcrossLayers_UsesTheLastByteForMagnitudeRefinement(CancellationToken token)
    {
        Jpeg2000HighThroughputLayerInputLayer[] layers = [new([new(1, [0, 0x62, 0]), new(1, [0x03])]), new([new(1, [0])])];
        var source = Jpeg2000HighThroughputLayerInput.CreateLayered(layers, RefinedPlane, false);
        var samples = new int[BlockWidth];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        await Assert.That(samples.AsSpan().SequenceEqual([Midpoint + RefinedPlane, Midpoint - 1])).IsTrue();
    }

    /// <summary>Rejects refinement bytes when the cleanup segment of that high throughput set is empty.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_RefinementAfterEmptyCleanup_RejectsTheCodestream(CancellationToken token)
    {
        const int Planes = 3;
        Jpeg2000HighThroughputLayerInputLayer[] layers = [new([new(1, [0, 0x62, 0]), new(RefinedPlane, [])]), new([new(1, []), new(1, [0x03])])];
        var source = Jpeg2000HighThroughputLayerInput.CreateLayered(layers, Planes, true);
        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(source, new int[BlockWidth], token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the later Annex C table and the sample order at an odd bottom edge.</summary>
    /// <param name="token">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Cleanup_PaddedBottomQuad_UsesTheLaterContextTable(CancellationToken token)
    {
        const int Height = 3;
        Span<int> samples = stackalloc int[BlockWidth * Height];

        // First table: context 0, rho 0xF, code 0x5B. Later table: context 5, rho 0x5, code 0x0E.
        Jpeg2000HighThroughputCleanup.Decode([0x2A, 0x75, 0xB3, 0], new Jpeg2000HighThroughputRectangle<int>(samples, BlockWidth, Height, BlockWidth), 1, token);
        await Assert.That(samples.SequenceEqual([1, 1, -1, -1, 1, -1])).IsTrue();
    }

    /// <summary>Checks the interleaved residual prefix, suffix and extension codes against T.814 Table 3.</summary>
    /// <param name="code">The interleaved bits with the first bit at the least significant end.</param>
    /// <param name="initial">Whether the pair is on the first quad row.</param>
    /// <param name="second">Whether the second residual is positive.</param>
    /// <param name="bias">Whether adaptive run length signals the two-residual bias in the initial row.</param>
    /// <param name="left">The expected first residual.</param>
    /// <param name="right">The expected second residual.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x01, false, false, false, 1, 0)]
    [Arguments(0x05, true, true, true, 3, 4)]
    [Arguments(0x14, true, true, false, 4, 1)]
    [Arguments(0x2E0, false, false, false, 41, 0)]
    public async Task Residuals_TableThree_DecodesTheInterleavedValues(int code, bool initial, bool second, bool bias, int left, int right)
    {
        const int Nibble = 4;
        const int NibbleMask = 0xF;
        const int SuffixBytes = 3;
        byte[] suffix = [(byte)(code >> Nibble), (byte)(((code & NibbleMask) << Nibble) | SuffixBytes), 0];
        ReadOnlySpan<byte> adaptiveRunLengthBytes = bias ? [0x02, 0] : [0x82, 0];
        var adaptiveRunLength = new Jpeg2000HighThroughputAdaptiveRunLengthSymbols(adaptiveRunLengthBytes);
        var variableLengthCode = new Jpeg2000HighThroughputBackwardBits(suffix, false);
        var residuals = Jpeg2000HighThroughputResiduals.Read(initial, true, second, ref adaptiveRunLength, ref variableLengthCode);
        await Assert.That(residuals).IsEqualTo(new(left, right));
    }

    /// <summary>Builds a complete codestream from the Annex C code 0x06 for a positive or negative unit coefficient.</summary>
    /// <param name="sign">The MagSgn sign bit for the first coefficient.</param>
    /// <param name="refinement">The two directions' refinement bits when the set has more than one pass.</param>
    /// <param name="passes">The number of coding passes to describe.</param>
    /// <returns>A standalone codestream assembled from the standard's syntax.</returns>
    private static byte[] Create(byte sign, byte refinement, int passes)
    {
        const int PacketCodeSpace = 16;
        Span<byte> packet = stackalloc byte[PacketCodeSpace];
        var length = WritePacket(packet, sign, refinement, passes, Jpeg2000Packet.InitialLengthBits);
        return Jpeg2000HighThroughputLayerInput.CreateCodestream(packet[..length], 1, false);
    }

    /// <summary>Writes one section B.10 packet with separate lengths for cleanup and refinement.</summary>
    /// <param name="destination">The packet header and bodies.</param>
    /// <param name="sign">The sign of the cleanup coefficient.</param>
    /// <param name="refinement">The refinement byte.</param>
    /// <param name="passes">The number of included passes.</param>
    /// <param name="lengthBits">Lblock, with one extra bit in the mixed high throughput vector.</param>
    /// <returns>The bytes written.</returns>
    private static int WritePacket(Span<byte> destination, byte sign, byte refinement, int passes, int lengthBits)
    {
        const int PresentAndIncluded = 0x3;
        const int CleanupLength = 3;
        const int QuantizedPlanes = 9;
        var writer = new Jpeg2000EncodePacketHeaderWriter(destination);
        writer.Write(PresentAndIncluded, BlockWidth);
        writer.Write(1, QuantizedPlanes - (passes == 1 ? 1 : RefinedPlane) + 1);
        Jpeg2000EncodePacket.WritePassCount(ref writer, passes);
        writer.Write(lengthBits == Jpeg2000Packet.InitialLengthBits ? 0 : 0b10, lengthBits - Jpeg2000Packet.InitialLengthBits + 1);
        writer.Write(CleanupLength, lengthBits);
        if (passes > 1)
        {
            writer.Write(1, lengthBits + BitOperations.Log2((uint)(passes - 1)));
        }

        var start = writer.Finish();
        ReadOnlySpan<byte> cleanup = [sign, 0x62, 0];
        cleanup.CopyTo(destination[start..]);
        var end = start + cleanup.Length;
        if (passes > 1)
        {
            destination[end] = refinement;
            end++;
        }

        return end;
    }

    /// <summary>Computes the expected samples from the deliberately small known wire grammar.</summary>
    /// <param name="input">The generated sign and refinement bits.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether both samples match independently decoded values.</returns>
    private static bool Matches(Case input, CancellationToken token)
    {
        const int SignMask = 0x02;
        var passes = input.MagnitudeRefinement ? Jpeg2000HighThroughputCoding.PassesPerSet : RefinedPlane;
        var source = Create(input.Negative ? (byte)1 : (byte)0, input.Bits, passes);
        Span<int> samples = stackalloc int[BlockWidth];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        var refinement = input.Bits & 1;
        var firstMagnitude = RefinedPlane + (input.MagnitudeRefinement ? refinement : 0);
        var expectedSecond = (input.Bits & SignMask) == 0 ? refinement : -refinement;
        return samples[0] == Midpoint + (input.Negative ? -firstMagnitude : firstMagnitude)
            && samples[1] == Midpoint + expectedSecond
            && MatchesWide(source, samples, token);
    }

    /// <summary>Decodes the same codestream through the 64-bit coefficient path and compares it with the 32-bit result.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="expected">The 32-bit decoder's samples.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether every wide sample equals the 32-bit sample.</returns>
    private static bool MatchesWide(ReadOnlySpan<byte> source, ReadOnlySpan<int> expected, CancellationToken token)
    {
        var wide = new long[expected.Length];
        _ = Jpeg2000Decoder.DecodeWidePlanar(source, wide, token);
        for (var index = 0; index < expected.Length; index++)
        {
            if (wide[index] != expected[index])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes one placeholder-only packet followed by the remaining passes and first cleanup.</summary>
    /// <param name="input">The location of the first quality boundary and the coefficient sign.</param>
    /// <param name="token">Cancels the native decoding.</param>
    /// <returns>Whether the cleanup sign and final bit weight were restored.</returns>
    private static bool MatchesPlaceholder(PlaceholderCase input, CancellationToken token)
    {
        const int Depth = 3;
        const int Placeholders = Jpeg2000HighThroughputCoding.PassesPerSet * RefinedPlane;
        Jpeg2000HighThroughputLayerInputLayer[] layers = [new([new(input.Initial, [])]), new([new(Placeholders - input.Initial + 1, [input.Negative ? (byte)1 : (byte)0, 0x62, 0])])];
        var source = Jpeg2000HighThroughputLayerInput.CreateLayered(layers, Depth, false);
        Span<int> samples = stackalloc int[BlockWidth];
        _ = Jpeg2000Decoder.DecodePlanar(source, samples, token);
        return samples.SequenceEqual([Midpoint + (input.Negative ? -1 : 1), Midpoint]) && MatchesWide(source, samples, token);
    }

    /// <summary>Describes independently generated bits for both directions of the high throughput refinement stream.</summary>
    /// <param name="Negative">The cleanup coefficient sign.</param>
    /// <param name="Bits">The shared refinement byte.</param>
    /// <param name="MagnitudeRefinement">Whether the decoder consumes its refinement bit.</param>
    private readonly record struct Case(bool Negative, byte Bits, bool MagnitudeRefinement);

    /// <summary>Defines a generated placeholder packet and one signed cleanup coefficient.</summary>
    /// <param name="Initial">The count of placeholder passes in the first packet.</param>
    /// <param name="Negative">Whether the cleanup coefficient is negative.</param>
    private readonly record struct PlaceholderCase(int Initial, bool Negative);
}
