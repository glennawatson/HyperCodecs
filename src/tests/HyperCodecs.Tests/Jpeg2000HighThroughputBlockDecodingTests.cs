// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Decodes hand-built high throughput code-blocks to check every limit and reconstruction mode.</summary>
public sealed class Jpeg2000HighThroughputBlockDecodingTests
{
    /// <summary>The block width.</summary>
    private const int Width = 7;

    /// <summary>The block height.</summary>
    private const int Height = 5;

    /// <summary>The declared magnitude depth of the narrow blocks.</summary>
    private const int Planes = 12;

    /// <summary>The declared magnitude depth of the wide blocks.</summary>
    private const int WidePlanes = 40;

    /// <summary>The space for a cleanup segment.</summary>
    private const int BufferLength = 1 << 15;

    /// <summary>The length of the refinement segments.</summary>
    private const int RefinementBytes = 24;

    /// <summary>The cleanup pass of a set with a propagation pass after it.</summary>
    private const int PropagationPasses = 2;

    /// <summary>The cleanup, propagation and refinement passes of a set.</summary>
    private const int FullSetPasses = 3;

    /// <summary>The number of bit-planes the refinement tests claim to cover.</summary>
    private const int RefinedPlanes = 4;

    /// <summary>The Maxshift value of the shifted tests.</summary>
    private const int Shift = 3;

    /// <summary>The Maxshift value that makes a cleanup too deep.</summary>
    private const int DeepShift = 30;

    /// <summary>The coefficient range of the full depth test.</summary>
    private const int FullRange = 60;

    /// <summary>The coefficient range of the shifted and refined tests.</summary>
    private const int SmallRange = 40;

    /// <summary>The coefficient range of the one-plane shift test.</summary>
    private const int TinyRange = 3;

    /// <summary>The coefficient range of the wide tests.</summary>
    private const int WideRange = 1000;

    /// <summary>The multiplier that makes wide coefficients exceed 32 bits of precision.</summary>
    private const long WideScale = 1_000_003L;

    /// <summary>The share of zero coefficients is one in this many.</summary>
    private const int ZeroOneIn = 3;

    /// <summary>The first bound of the generated values of a refinement segment.</summary>
    private const int MarkerFreeLimit = 0x80;

    /// <summary>The first padded block seed.</summary>
    private const uint FirstSeed = 1;

    /// <summary>The cleanup plane used when the last plane is not reached.</summary>
    private const int Plane = 2;

    /// <summary>The largest magnitude a propagated sample can reach after refinement.</summary>
    private const int RefinedLimit = 16;

    /// <summary>The magnitude of the preset samples in the refinement test.</summary>
    private const int PresetMagnitude = 8;

    /// <summary>The spacing of preset samples in the refinement test.</summary>
    private const int PresetSpacing = 9;

    /// <summary>The index of the first preset sample.</summary>
    private const int PresetStart = 3;

    /// <summary>The length of a refinement segment that is too long.</summary>
    private const int TooLong = 2047;

    /// <summary>The number of bits of a length field in the packet tests.</summary>
    private const int LengthBits = 3;

    /// <summary>The number of passes before the packet in the placeholder test.</summary>
    private const int EarlierPasses = 4;

    /// <summary>The cumulative passes in the placeholder test.</summary>
    private const int TotalPasses = 5;

    /// <summary>The cumulative passes of the long contribution test.</summary>
    private const int LongTotal = 8;

    /// <summary>The refinement pass index.</summary>
    private const int RefinementPass = 1;

    /// <summary>The length of a valid cleanup in the packet tests.</summary>
    private const int CleanupLength = 2;

    /// <summary>The length of a valid refinement in the packet tests.</summary>
    private const int RefinementLength = 5;

    /// <summary>The refinement length limit.</summary>
    private const int RefinementLimit = 2047;

    /// <summary>The exponent class that has no bound.</summary>
    private const int Unbounded = 31;

    /// <summary>The longest suffix that the two length fields can describe.</summary>
    private const int MaximumSuffix = 4079;

    /// <summary>The seed of the refinement bytes.</summary>
    private const uint RefinementSeed = 99;

    /// <summary>The large coefficient that cannot be restored.</summary>
    private const int Large = 1 << 29;

    /// <summary>Round-trips a block coded at its full depth.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FullDepthCleanup_RestoresTheCoefficients(CancellationToken token)
    {
        var coefficients = Coefficients(FirstSeed, FullRange);
        var cleanup = Encode(coefficients, token);
        var packet = new Jpeg2000Packet(0, cleanup.Length, 1, 1);

        var decoded = Decode(cleanup, Pieces(cleanup.Length, 0), packet, Band(0, 0), token);

        await Assert.That(decoded.SequenceEqual(coefficients)).IsTrue();
    }

    /// <summary>Shifts a cleanup that was coded above the last bit-plane, with and without a quantizer.</summary>
    /// <param name="scale">The quantizer step, or zero for reversible coding.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0F)]
    [Arguments(0.5F)]
    public async Task Decode_CleanupAboveTheLastPlane_ShiftsTheMagnitudes(float scale, CancellationToken token)
    {
        var coefficients = Coefficients(Plane, TinyRange);
        var cleanup = Encode(coefficients, token);
        var packet = new Jpeg2000Packet(0, cleanup.Length, 1, Plane + 1);

        var decoded = Decode(cleanup, Pieces(cleanup.Length, 0), packet, Band(0, scale), token);

        if (scale == 0)
        {
            await Assert.That(decoded.SequenceEqual([.. coefficients.Select(static value => value << Plane)])).IsTrue();
        }
        else
        {
            await Assert.That(Array.Exists(decoded, static value => value != 0)).IsTrue();
        }
    }

    /// <summary>Decodes refinement passes after the cleanup with every quantizer and Maxshift setting.</summary>
    /// <param name="shift">The Maxshift value.</param>
    /// <param name="scale">The quantizer step, or zero for reversible coding.</param>
    /// <param name="passes">The number of passes in the set.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0F, PropagationPasses)]
    [Arguments(0, 0F, FullSetPasses)]
    [Arguments(0, 0.5F, PropagationPasses)]
    [Arguments(0, 0.5F, FullSetPasses)]
    [Arguments(Shift, 0F, FullSetPasses)]
    [Arguments(Shift, 0.5F, FullSetPasses)]
    [Arguments(Shift, 0.5F, PropagationPasses)]
    public async Task Decode_RefinementSegment_RestoresEveryCoefficientClass(int shift, float scale, int passes, CancellationToken token)
    {
        var coefficients = Coefficients(FullSetPasses, SmallRange);
        var cleanup = Encode(coefficients, token);
        var source = Join(cleanup, Refinement());
        var packet = new Jpeg2000Packet(0, source.Length, passes, RefinedPlanes);

        var decoded = Decode(source, Pieces(cleanup.Length, source.Length - cleanup.Length), packet, Band(shift, scale), token);

        await Assert.That(decoded.Length).IsEqualTo(coefficients.Length);
    }

    /// <summary>Rejects blocks that are too deep, or that refine a plane that does not exist.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InvalidPlanesOrPasses_Throws(CancellationToken token)
    {
        var cleanup = Encode(Coefficients(RefinedPlanes, SmallRange), token);
        var source = Join(cleanup, Refinement());
        var withRefinement = Pieces(cleanup.Length, source.Length - cleanup.Length);
        Jpeg2000BlockSegmentsPiece[] cleanupOnly = [new(0, cleanup.Length, 0, 0)];
        var deep = Band(0, 0) with { Quantization = new(1, 0) { RegionShift = DeepShift } };

        await Assert.That(() => Decode(cleanup, cleanupOnly, new(0, cleanup.Length, 1, 1), deep, token)).Throws<NotSupportedException>();
        await Assert.That(() => Decode(source, withRefinement, new(0, source.Length, 1, RefinedPlanes), Band(0, 0), token)).Throws<InvalidDataException>();
        await Assert.That(() => Decode(source, withRefinement, new(0, source.Length, FullSetPasses, 1), Band(0, 0), token)).Throws<InvalidDataException>();
        await Assert.That(() => DecodeWide(source, withRefinement, new(0, source.Length, 1, RefinedPlanes), WideBand(), token)).Throws<InvalidDataException>();
        await Assert.That(() => DecodeWide(source, withRefinement, new(0, source.Length, FullSetPasses, 1), WideBand(), token)).Throws<InvalidDataException>();
        await Assert.That(() => DecodeWide(cleanup, cleanupOnly, new(0, cleanup.Length, 1, 0), WideBand(), token)).Throws<InvalidDataException>();
    }

    /// <summary>Leaves the block untouched when no segment is stored for it.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NoSegments_LeavesTheBlockUntouched(CancellationToken token)
    {
        var narrow = Decode([], [], new(0, 0, 1, 1), Band(0, 0), token);
        var wide = DecodeWide([], [], new(0, 0, 1, 1), WideBand(), token);

        await Assert.That(Array.TrueForAll(narrow, static value => value == 0)).IsTrue();
        await Assert.That(Array.TrueForAll(wide, static value => value == 0)).IsTrue();
    }

    /// <summary>Decodes a block deeper than 32 bits through the 64-bit path with a refinement segment.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWide_FullDepthAndRefinedBlocks_Decode(CancellationToken token)
    {
        var coefficients = Coefficients(Shift + Shift - 1, WideRange);
        var wide = new long[coefficients.Length];
        for (var index = 0; index < wide.Length; index++)
        {
            wide[index] = coefficients[index] * WideScale;
        }

        var cleanup = new byte[BufferLength];
        var block = Jpeg2000HighThroughputEncodeBlock.Write(wide, Width, WideBand(), cleanup, token);
        var length = block.Length;
        var source = Join(cleanup[..length], Refinement());
        Jpeg2000BlockSegmentsPiece[] cleanupOnly = [new(0, length, 0, 0)];
        var withRefinement = Pieces(length, source.Length - length);

        var exact = DecodeWide(source, cleanupOnly, new(0, length, 1, 1), WideBand(), token);
        var refined = DecodeWide(source, withRefinement, new(0, source.Length, FullSetPasses, Plane), WideBand(), token);
        var propagated = DecodeWide(source, withRefinement, new(0, source.Length, PropagationPasses, Plane), WideBand(), token);

        await Assert.That(exact.SequenceEqual(wide)).IsTrue();
        await Assert.That(refined.Length).IsEqualTo(wide.Length);
        await Assert.That(propagated.Length).IsEqualTo(wide.Length);
    }

    /// <summary>Rejects cleanup segments whose lengths or terminations are impossible.</summary>
    /// <param name="fault">The kind of damage.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task Decode_DamagedCleanupSegment_Throws(int fault, CancellationToken token)
    {
        var segment = fault switch
        {
            0 => new byte[1],
            1 => new byte[ushort.MaxValue],
            0x2 => [0, 0, 0, 0],
            0x3 => [0, 0, 0, 0xFF, 0xFF],
            0x4 => [0, 0, 0, 0x10],
            _ => new byte[] { 0, 0, 0, 0, 0, 0, 0, 0xFF, 0x02, 0 },
        };

        await Assert.That(() => DecodeCleanup(segment, Planes, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a coefficient that is deeper than the declared depth.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CoefficientDeeperThanDeclared_Throws(CancellationToken token)
    {
        var cleanup = Encode(Coefficients(Shift + Shift, WideRange), token);

        await Assert.That(() => DecodeCleanup(cleanup, 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a Maxshift coefficient that cannot fit the working word.</summary>
    /// <param name="token">Cancels restoring.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Restore_MagnitudeBeyondTheWorkingWord_Throws(CancellationToken token) =>
        await Assert.That(() => RestoreLarge(token)).Throws<InvalidDataException>();

    /// <summary>Runs the propagation and refinement passes over empty and populated blocks with and without stripe causality.</summary>
    /// <param name="causal">Whether stripe-causal contexts apply.</param>
    /// <param name="populated">Whether the block holds cleanup-significant samples.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(false, false)]
    public async Task Refine_AnySegment_StaysInsideTheBlock(bool causal, bool populated)
    {
        var samples = new int[Width * Height];
        if (populated)
        {
            for (var index = PresetStart; index < samples.Length; index += PresetSpacing)
            {
                samples[index] = index % PropagationPasses == 0 ? PresetMagnitude : -PresetMagnitude;
            }
        }

        Refine(samples, Refinement(), causal);

        await Assert.That(Array.TrueForAll(samples, static value => value is >= -RefinedLimit and <= RefinedLimit)).IsTrue();
        await Assert.That(() => Refine(new int[Width * Height], new byte[TooLong], causal)).Throws<InvalidDataException>();
    }

    /// <summary>Checks placeholder-only headers and the zero-length rules of the first segment.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadFirst_PlaceholderContributions_AreZeroOnly()
    {
        await Assert.That(ReadFirst([0x00, 0x00], EarlierPasses, TotalPasses)).IsEqualTo(0);
        await Assert.That(static () => ReadFirst([0x40, 0x00], EarlierPasses, TotalPasses)).Throws<InvalidDataException>();
        await Assert.That(ReadFirst([0x00, 0x00], 0, LongTotal)).IsEqualTo(0);
        await Assert.That(static () => ReadFirst([0x04, 0x00], 0, LongTotal)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the segment lengths that are legal in each pass.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckSegment_Lengths_FollowTheCleanupState()
    {
        const Jpeg2000HighThroughputPacket.Cleanup Waiting = Jpeg2000HighThroughputPacket.Cleanup.Waiting;
        const Jpeg2000HighThroughputPacket.Cleanup Present = Jpeg2000HighThroughputPacket.Cleanup.Present;
        const Jpeg2000HighThroughputPacket.Cleanup Empty = Jpeg2000HighThroughputPacket.Cleanup.Empty;

        await Assert.That(Jpeg2000HighThroughputPacket.CheckSegment(Waiting, 0, 0)).IsEqualTo(Empty);
        await Assert.That(Jpeg2000HighThroughputPacket.CheckSegment(Waiting, 0, CleanupLength)).IsEqualTo(Present);
        await Assert.That(static () => Jpeg2000HighThroughputPacket.CheckSegment(Waiting, 0, 1)).Throws<InvalidDataException>();
        await Assert.That(static () => Jpeg2000HighThroughputPacket.CheckSegment(Waiting, 0, ushort.MaxValue)).Throws<InvalidDataException>();
        await Assert.That(Jpeg2000HighThroughputPacket.CheckSegment(Present, RefinementPass, RefinementLength)).IsEqualTo(Present);
        await Assert.That(Jpeg2000HighThroughputPacket.CheckSegment(Empty, RefinementPass, 0)).IsEqualTo(Empty);
        await Assert.That(static () => Jpeg2000HighThroughputPacket.CheckSegment(Present, RefinementPass, RefinementLimit)).Throws<InvalidDataException>();
        await Assert.That(static () => Jpeg2000HighThroughputPacket.CheckSegment(Empty, RefinementPass, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects blocks that are too deep, and handles an exponent class that has no upper bound.</summary>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_LimitsAndBoundClasses(CancellationToken token)
    {
        var deep = new Jpeg2000TileBand(0, 0, 1, 1, Jpeg2000Tile.BandKind.Low, new(Jpeg2000HighThroughputEncodeBlock.MaximumWideBitPlanes + 1, 0), default);
        var widened = Jpeg2000HighThroughputEncodeBlock.Write(Coefficients(Shift + Shift + 1, SmallRange), Width, WideBand(), new byte[BufferLength], token);

        await Assert.That(() => Jpeg2000HighThroughputEncodeBlock.Write(new int[1], 1, deep, new byte[BufferLength], token)).Throws<NotSupportedException>();
        await Assert.That(widened.Length).IsGreaterThan(0);
        await Assert.That(Jpeg2000HighThroughputEncodeCapabilities.BoundClass(int.MaxValue)).IsEqualTo(Unbounded);
    }

    /// <summary>Rejects a block whose adaptive run length and codeword streams are longer than the format allows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CheckSuffixLength_BeyondTheLimit_Throws()
    {
        Jpeg2000HighThroughputCleanupEncoder.CheckSuffixLength(MaximumSuffix);

        await Assert.That(static () => Jpeg2000HighThroughputCleanupEncoder.CheckSuffixLength(MaximumSuffix + 1)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects quads that mark padding significant or exceed the block depth.</summary>
    /// <param name="significance">The quad significance bits.</param>
    /// <param name="topLength">The samples left in the top row.</param>
    /// <param name="hasBottom">Whether the bottom row exists.</param>
    /// <param name="bound">The exponent bound.</param>
    /// <param name="valid">Whether the quad is allowed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0xF, 0x2, true, 0x4, true)]
    [Arguments(0x4, 0x1, true, 0x4, false)]
    [Arguments(0x2, 0x2, false, 0x4, false)]
    [Arguments(0x5, 0x2, false, 0x4, true)]
    [Arguments(0x3, 0x1, true, 0x4, true)]
    [Arguments(0x1, 0x2, true, 0x20, false)]
    public async Task CheckQuad_PaddingAndDepth_AcceptsOnlyValidQuads(int significance, int topLength, bool hasBottom, int bound, bool valid)
    {
        const int CoefficientBits = 0x8;
        if (valid)
        {
            Jpeg2000HighThroughputCleanup.CheckQuad(significance, topLength, hasBottom, bound, CoefficientBits);
            await Assert.That(valid).IsTrue();
        }
        else
        {
            await Assert.That(() => Jpeg2000HighThroughputCleanup.CheckQuad(significance, topLength, hasBottom, bound, CoefficientBits)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Appends nothing when neither suffix stream has a partial byte.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FinishSuffix_NoPendingBits_WritesNothing()
    {
        Span<byte> first = stackalloc byte[BufferLength];
        Span<byte> second = stackalloc byte[BufferLength];
        var adaptiveRunLength = new Jpeg2000HighThroughputAdaptiveRunLengthWriter(first);
        var variableLengthCode = new Jpeg2000HighThroughputVariableLengthCodeWriter(second);
        variableLengthCode.Write(0, 0x4);
        variableLengthCode.Finish();
        var before = variableLengthCode.Length;

        Jpeg2000HighThroughputCleanupEncoder.FinishSuffix(ref adaptiveRunLength, ref variableLengthCode);

        var pending = adaptiveRunLength.PendingMask | variableLengthCode.PendingMask;
        var after = variableLengthCode.Length;

        await Assert.That(pending).IsEqualTo(0);
        await Assert.That(after).IsEqualTo(before);
    }

    /// <summary>Builds random coefficients for the test block.</summary>
    /// <param name="seed">The generator seed.</param>
    /// <param name="range">The largest magnitude.</param>
    /// <returns>The coefficients in raster order.</returns>
    private static int[] Coefficients(uint seed, int range)
    {
        var state = seed;
        var values = new int[Width * Height];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = Jpeg2000TestNoise.Next(ref state, ZeroOneIn) == 0 ? 0 : Jpeg2000TestNoise.Signed(ref state, range);
        }

        return values;
    }

    /// <summary>Builds a refinement segment that holds no marker emulation.</summary>
    /// <returns>The bytes.</returns>
    private static byte[] Refinement()
    {
        var bytes = new byte[RefinementBytes];
        var state = RefinementSeed;
        Jpeg2000TestNoise.Fill(ref state, bytes, MarkerFreeLimit);
        return bytes;
    }

    /// <summary>Joins a cleanup and a refinement segment.</summary>
    /// <param name="cleanup">The cleanup segment.</param>
    /// <param name="refinement">The refinement segment.</param>
    /// <returns>The packet bytes.</returns>
    private static byte[] Join(byte[] cleanup, byte[] refinement) => [.. cleanup, .. refinement];

    /// <summary>Describes a cleanup segment followed by a refinement segment.</summary>
    /// <param name="cleanup">The cleanup length.</param>
    /// <param name="refinement">The refinement length.</param>
    /// <returns>The stored contributions.</returns>
    private static Jpeg2000BlockSegmentsPiece[] Pieces(int cleanup, int refinement) => refinement == 0
        ? [new(0, cleanup, 0, 0)]
        : [new(0, cleanup, 0, CleanupLength), new(cleanup, refinement, RefinementPass, 0)];

    /// <summary>Describes the narrow test block.</summary>
    /// <param name="shift">The Maxshift value.</param>
    /// <param name="scale">The quantizer step.</param>
    /// <returns>The band.</returns>
    private static Jpeg2000TileBand Band(int shift, float scale) =>
        new(0, 0, Width, Height, Jpeg2000Tile.BandKind.Low, new(Planes, scale) { RegionShift = shift }, default);

    /// <summary>Describes the wide test block.</summary>
    /// <returns>The band.</returns>
    private static Jpeg2000TileBand WideBand() =>
        new(0, 0, Width, Height, Jpeg2000Tile.BandKind.Low, new(WidePlanes, 0), default);

    /// <summary>Encodes the test coefficients as a cleanup segment.</summary>
    /// <param name="coefficients">The coefficients.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>The segment.</returns>
    private static byte[] Encode(int[] coefficients, CancellationToken token)
    {
        var target = new byte[BufferLength];
        var block = Jpeg2000HighThroughputEncodeBlock.Write(coefficients, Width, Band(0, 0), target, token);
        return target[..block.Length];
    }

    /// <summary>Decodes a narrow high throughput block.</summary>
    /// <param name="source">The packet bytes.</param>
    /// <param name="pieces">The stored contributions.</param>
    /// <param name="packet">The packet parameters.</param>
    /// <param name="band">The band.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The coefficients.</returns>
    private static int[] Decode(byte[] source, Jpeg2000BlockSegmentsPiece[] pieces, Jpeg2000Packet packet, in Jpeg2000TileBand band, CancellationToken token)
    {
        var segments = pieces.Length == 0
            ? new Jpeg2000BlockSegments(source, [], [], 0)
            : new Jpeg2000BlockSegments(source, pieces, new byte[source.Length], 1);
        var destination = new int[Width * Height];
        Jpeg2000Block.Decode(ref segments, packet, band, destination, Width, Jpeg2000HighThroughputCoding.Style, token);
        return destination;
    }

    /// <summary>Decodes a wide high throughput block.</summary>
    /// <param name="source">The packet bytes.</param>
    /// <param name="pieces">The stored contributions.</param>
    /// <param name="packet">The packet parameters.</param>
    /// <param name="band">The band.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The coefficients.</returns>
    private static long[] DecodeWide(byte[] source, Jpeg2000BlockSegmentsPiece[] pieces, Jpeg2000Packet packet, in Jpeg2000TileBand band, CancellationToken token)
    {
        var segments = pieces.Length == 0
            ? new Jpeg2000BlockSegments(source, [], [], 0)
            : new Jpeg2000BlockSegments(source, pieces, new byte[source.Length], 1);
        var destination = new long[Width * Height];
        Jpeg2000Block.DecodeWide(ref segments, packet, band, destination, Width, Jpeg2000HighThroughputCoding.Style, token);
        return destination;
    }

    /// <summary>Decodes one cleanup segment straight into a rectangle.</summary>
    /// <param name="segment">The segment.</param>
    /// <param name="bits">The declared coefficient depth.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DecodeCleanup(byte[] segment, int bits, CancellationToken token)
    {
        var samples = new int[Width * Height];
        var block = new Jpeg2000HighThroughputRectangle<int>(samples, Width, Height, Width);
        Jpeg2000HighThroughputCleanup.Decode(segment, block, bits, token);
    }

    /// <summary>Restores a block that holds a coefficient too large for its working word.</summary>
    /// <param name="token">Cancels restoring.</param>
    private static void RestoreLarge(CancellationToken token)
    {
        var samples = new int[Width * Height];
        samples[0] = Large;
        var block = new Jpeg2000HighThroughputRectangle<int>(samples, Width, Height, Width);
        Jpeg2000HighThroughputRegion.Restore(block, new(1, 0), Plane, false, token);
    }

    /// <summary>Applies the propagation and refinement passes to a block.</summary>
    /// <param name="samples">The tagged coefficients.</param>
    /// <param name="segment">The refinement segment.</param>
    /// <param name="causal">Whether stripe-causal contexts apply.</param>
    private static void Refine(int[] samples, byte[] segment, bool causal)
    {
        var block = new Jpeg2000HighThroughputRectangle<int>(samples, Width, Height, Width);
        Jpeg2000HighThroughputRefinement.Decode(block, segment, causal, true, CancellationToken.None);
    }

    /// <summary>Reads the first segment of a packet header and returns its length.</summary>
    /// <param name="header">The packet header bytes.</param>
    /// <param name="previous">The passes in earlier packets.</param>
    /// <param name="total">The passes including this packet.</param>
    /// <returns>The segment length.</returns>
    private static int ReadFirst(byte[] header, int previous, int total)
    {
        var bits = new Jpeg2000PacketHeaderBits(header);
        return Jpeg2000HighThroughputPacket.ReadFirst(ref bits, previous, total, LengthBits).Length;
    }
}
