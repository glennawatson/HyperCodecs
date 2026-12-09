// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex D codeword framing, raw bits, and COD options.</summary>
public sealed class Jpeg2000BlockStyleTests
{
    /// <summary>Enables all flags that do not add symbols to the first cleanup pass.</summary>
    private const Jpeg2000BlockStyle FirstPassOptions = Jpeg2000BlockStyle.All & ~Jpeg2000BlockStyle.SegmentationSymbols;

    /// <summary>The released original single-block codestream.</summary>
    private const string Fixture = "image-jpeg2000.j2k";

    /// <summary>Checks the start and extent of the segments at and after the raw-coding threshold.</summary>
    /// <param name="pass">The starting coding-pass index.</param>
    /// <param name="available">The number of passes contributed by the packet.</param>
    /// <param name="first">The first coding pass in the segment.</param>
    /// <param name="count">The passes belonging to this segment in the current packet.</param>
    /// <param name="isRaw">Whether the segment uses raw symbols.</param>
    /// <returns>A task that completes after checking the pass framing.</returns>
    [Test]
    [Arguments(0, 5, 0, 5, false)]
    [Arguments(9, 4, 0, 1, false)]
    [Arguments(10, 1, 10, 1, true)]
    [Arguments(10, 4, 10, 2, true)]
    [Arguments(11, 3, 10, 1, true)]
    [Arguments(12, 3, 12, 1, false)]
    [Arguments(13, 3, 13, 2, true)]
    public async Task Bypass_PacketCanEndInsideSegment(int pass, int available, int first, int count, bool isRaw)
    {
        const Jpeg2000BlockStyle Bypass = Jpeg2000BlockStyle.Bypass;
        const Jpeg2000BlockStyle Terminated = Bypass | Jpeg2000BlockStyle.TerminateEachPass;
        await Assert.That(Jpeg2000CodingPasses.SegmentStart(Bypass, pass)).IsEqualTo(first);
        await Assert.That(Jpeg2000CodingPasses.SegmentPasses(Bypass, pass, available)).IsEqualTo(count);
        await Assert.That(Jpeg2000CodingPasses.IsRaw(Bypass, pass)).IsEqualTo(isRaw);
        await Assert.That(Jpeg2000CodingPasses.SegmentStart(Terminated, pass)).IsEqualTo(pass);
        await Assert.That(Jpeg2000CodingPasses.SegmentPasses(Terminated, pass, available)).IsEqualTo(1);
        await Assert.That(Jpeg2000CodingPasses.IsRaw(Terminated, pass)).IsEqualTo(isRaw);
    }

    /// <summary>Checks that only pieces belonging to the same segment are gathered.</summary>
    /// <returns>A task that completes after checking all three requested segments.</returns>
    [Test]
    public async Task ReadPieces_MissingSegmentDoesNotConsumeNextOne()
    {
        const int SecondOffset = 3;
        const int ThirdOffset = 5;
        const int SecondPiece = 2;
        const int ThirdPiece = 3;
        const int RawPass = 10;
        const int LastPass = 12;
        const int ScratchLength = 3;
        Span<byte> scratch = stackalloc byte[ScratchLength];
        var segments = new Jpeg2000BlockSegments(
            "abwcxde"u8,
            [new(0, SecondPiece, 0, SecondPiece), new(SecondOffset, 1, 0, ThirdPiece), new(ThirdOffset, SecondPiece, LastPass, 0)],
            scratch,
            1);
        var assembled = segments.Read(0).SequenceEqual("abc"u8);
        var missing = segments.Read(RawPass).IsEmpty;
        var intact = segments.Read(LastPass).SequenceEqual("de"u8);
        await Assert.That(assembled).IsTrue();
        await Assert.That(missing).IsTrue();
        await Assert.That(intact).IsTrue();
    }

    /// <summary>Checks that the stuffed bit is skipped and an omitted suffix is read as one bits.</summary>
    /// <returns>A task that completes after checking the raw bits.</returns>
    [Test]
    public async Task RawSymbols_AfterAllOnesByte_UsesSevenBitsBeforePadding()
    {
        const int Twelve = 12;
        const int Sixteen = 16;
        const uint Expected = 0xFFAB;
        var reader = new Jpeg2000RawSymbols([0xFF, 0x55]);
        var flags = (byte)Twelve;
        var value = 0U;
        for (var index = 0; index < Sixteen; index++)
        {
            value = (value << 1) | (uint)Read(ref reader, ref flags);
        }

        await Assert.That(value).IsEqualTo(Expected);
        await Assert.That(flags).IsEqualTo((byte)Twelve);
    }

    /// <summary>Checks that a nonzero stuffed bit is rejected instead of being silently dropped.</summary>
    /// <returns>A task that completes once the bad bit has been rejected.</returns>
    [Test]
    public async Task RawSymbols_NonzeroStuffing_RejectsData() =>
        await Assert.That(static () => ReadBadStuffing()).Throws<InvalidDataException>();

    /// <summary>Allows padding at a quality cut, but still expects a real check symbol at a termination.</summary>
    /// <param name="token">Cancels coefficient decoding.</param>
    /// <returns>A task that completes after testing both kinds of segment end.</returns>
    [Test]
    public async Task SegmentationSymbol_PaddingAllowedOnlyAtUnterminatedQualityCut(CancellationToken token)
    {
        const int PartialDepth = 2;
        const Jpeg2000BlockStyle Segmentation = Jpeg2000BlockStyle.SegmentationSymbols;
        await Assert.That(DecodeEmptyCodeword(Segmentation, PartialDepth, token)).IsEqualTo(0);
        await Assert.That(() => DecodeEmptyCodeword(Segmentation | Jpeg2000BlockStyle.TerminateEachPass, PartialDepth, token))
            .Throws<InvalidDataException>();
        await Assert.That(() => DecodeEmptyCodeword(Segmentation, 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes raw propagation, sign and refinement after the initial MQ segment.</summary>
    /// <param name="terminated">Whether every coding pass has its own segment and fresh contexts.</param>
    /// <param name="token">Cancels coding the test block.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_BypassSignAndRefinement_RestoresBothCoefficients(bool terminated, CancellationToken token)
    {
        const int Width = 2;
        const int Capacity = 256;
        const int FullPlanes = 5;
        const int ArithmeticPasses = 10;
        const int RawPasses = 2;
        const int TotalPasses = ArithmeticPasses + RawPasses;
        const int FirstCoefficient = 8;
        const int ExpectedFirst = (FirstCoefficient * 2) + 1;
        const byte RawBoth = 0xE0; // Significance, negative sign, refinement.
        const byte RawSign = 0xC0; // Significance and negative sign, separately terminated.
        const byte RawRefinement = 0x80;
        var band = new Jpeg2000TileBand(0, 0, Width, 1, Jpeg2000Tile.BandKind.Low, new(FullPlanes, 0), default);
        ReadOnlySpan<short> initial = [FirstCoefficient, 0];
        Span<byte> source = stackalloc byte[Capacity];
        Span<Jpeg2000BlockSegmentsPiece> pieces = stackalloc Jpeg2000BlockSegmentsPiece[TotalPasses];
        var style = Jpeg2000BlockStyle.Bypass;
        if (terminated)
        {
            style |= Jpeg2000BlockStyle.ResetContexts | Jpeg2000BlockStyle.TerminateEachPass;
            Span<int> lengths = stackalloc int[ArithmeticPasses];
            _ = Jpeg2000EncodeCodewords.WriteCodewords(initial, Width, band, source, lengths, new(style, false), token);
            var offset = 0;
            for (var pass = 0; pass < lengths.Length; pass++)
            {
                var length = lengths[pass];
                pieces[pass] = new(offset + 1, length, pass, pass + RawPasses);
                offset += length + 1;
            }

            source[offset] = RawSign;
            source[offset + 1] = RawRefinement;
            pieces[ArithmeticPasses] = new(offset, 1, ArithmeticPasses, TotalPasses);
            pieces[^1] = new(offset + 1, 1, TotalPasses - 1, 0);
        }
        else
        {
            var block = Jpeg2000EncodeBlock.WriteBand(initial, Width, band, source, token);
            source[block.Length + 1] = RawBoth;
            pieces[0] = new(1, block.Length, 0, RawPasses);
            pieces[1] = new(block.Length + 1, 1, ArithmeticPasses, 0);
        }

        var segments = new Jpeg2000BlockSegments(source, pieces[..(terminated ? TotalPasses : RawPasses)], [], 1);
        var packet = new Jpeg2000Packet(0, 0, TotalPasses, FullPlanes);
        var pixels = new int[Width];
        Jpeg2000Block.Decode(ref segments, packet, band, pixels, Width, style, token);
        await Assert.That(pixels[0]).IsEqualTo(ExpectedFirst);
        await Assert.That(pixels[1]).IsEqualTo(-1);
    }

    /// <summary>Rejects an invalid block before using its dimensions for stack storage.</summary>
    /// <param name="token">Cancels coefficient decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OversizedPaddedBlock_RejectsData(CancellationToken token)
    {
        const int Side = Jpeg2000Header.MaximumBlockSide;
        var band = new Jpeg2000TileBand(0, 0, Side, Side, Jpeg2000Tile.BandKind.Low, new(1, 0), default);
        var packet = new Jpeg2000Packet(0, 0, 1, 1);
        await Assert.That(() => Jpeg2000Block.Decode([], packet, band, [], Side, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a significant coefficient in the gap between Maxshift region and background planes.</summary>
    /// <param name="token">Cancels coefficient decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InvalidMaxshiftBackgroundPlane_RejectsData(CancellationToken token)
    {
        const int Capacity = 32;
        const int RegionShift = 4;
        const int BackgroundPlanes = 2;
        const int CodedPlanes = BackgroundPlanes + 1;
        Span<byte> scratch = stackalloc byte[Capacity];
        var writer = new Jpeg2000MqWriter(scratch);
        byte context = 0x08;
        writer.Write(ref context, 1);
        var bytes = writer.Finish().ToArray();
        var quantizer = new Jpeg2000QuantizationParameters(BackgroundPlanes, 0) { RegionShift = RegionShift };
        var band = new Jpeg2000TileBand(0, 0, 1, 1, Jpeg2000Tile.BandKind.Low, quantizer, default);
        var packet = new Jpeg2000Packet(0, bytes.Length, 1, CodedPlanes);
        var destination = new int[1];
        await Assert.That(() => Jpeg2000Block.Decode(bytes, packet, band, destination, 1, token)).Throws<InvalidDataException>();
    }

    /// <summary>Compares a styled first pass with the same pass in the default coding mode.</summary>
    /// <param name="token">Cancels loading or decoding.</param>
    /// <returns>A task that completes after comparing the rasters.</returns>
    [Test]
    public async Task Decode_FirstCleanupPass_UsesSameInitialContexts(CancellationToken token)
    {
        var original = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture), token);
        var basic = Jpeg2000LayerInput.BuildInitialPass(original, Jpeg2000BlockStyle.None, token);
        var styled = Jpeg2000LayerInput.BuildInitialPass(original, FirstPassOptions, token);
        var expected = ImageDecoders.Load(basic.Data, token);
        var actual = ImageDecoders.Load(styled.Data, token);
        await Assert.That(actual.Size).IsEqualTo(expected.Size);
        await Assert.That(actual.Pixels.Span.SequenceEqual(expected.Pixels.Span)).IsTrue();
    }

    /// <summary>Reads beyond an FF byte to reach a nonzero stuffed bit.</summary>
    private static void ReadBadStuffing()
    {
        const int FirstStuffedByte = 9;
        var reader = new Jpeg2000RawSymbols([0xFF, 0x80]);
        byte context = 0;
        for (var index = 0; index < FirstStuffedByte; index++)
        {
            _ = Read(ref reader, ref context);
        }
    }

    /// <summary>Decodes a first cleanup pass containing only Annex D.4.1 padding.</summary>
    /// <param name="style">Whether the pass must be terminated or can end at a quality cut.</param>
    /// <param name="planes">The total magnitude depth of the complete code-block.</param>
    /// <param name="token">Cancels coefficient decoding.</param>
    /// <returns>The reconstructed coefficient.</returns>
    private static int DecodeEmptyCodeword(Jpeg2000BlockStyle style, int planes, CancellationToken token)
    {
        var body = new Jpeg2000BlockSegments([]);
        var band = new Jpeg2000TileBand(0, 0, 1, 1, Jpeg2000Tile.BandKind.Low, new(planes, 0), default);
        Span<int> coefficient = stackalloc int[1];
        Jpeg2000Block.Decode(ref body, new(0, 0, 1, planes), band, coefficient, 1, style, token);
        return coefficient[0];
    }

    /// <summary>Reads a symbol through the same constrained interface used by the decoder.</summary>
    /// <typeparam name="TReader">The concrete reader.</typeparam>
    /// <param name="reader">The symbol source.</param>
    /// <param name="context">The optional arithmetic context.</param>
    /// <returns>The decoded symbol.</returns>
    private static int Read<TReader>(ref TReader reader, ref byte context)
        where TReader : IJpeg2000SymbolReader, allows ref struct => reader.Read(ref context);
}
