// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Tests;

/// <summary>Exercises the small AV1 still-image building blocks directly.</summary>
public sealed class Av1StillUnitTests
{
    /// <summary>The header of an open bitstream unit with an extension and a length field.</summary>
    private const byte ExtendedHeader = 0b0000_0110;

    /// <summary>The block size that selects the first partition context.</summary>
    private const int SmallBlock = 8;

    /// <summary>The coded tile height of the asymmetric block.</summary>
    private const int TallBlock = 16;

    /// <summary>The number of bytes in a tile of arithmetic-coded bits.</summary>
    private const int TileBytes = 8;

    /// <summary>The number of tile-sized parts in the overlap buffer.</summary>
    private const int BufferParts = 0x04;

    /// <summary>The luma of the first palette entry.</summary>
    private const byte First = 10;

    /// <summary>The luma of the second palette entry.</summary>
    private const byte Second = 20;

    /// <summary>The luma of the third palette entry.</summary>
    private const byte Third = 30;

    /// <summary>A quantizer index inside the third default probability bucket.</summary>
    private const int HighBucketQuantizer = 100;

    /// <summary>The expected output of the wide-canvas fill.</summary>
    private static readonly byte[] ExpectedFill = [0x7F, 0x7F, 0x7F, 0, 0, 0, 0x7F, 0x7F, 0x7F, 0, 0, 0];

    /// <summary>Gets the invalid units.</summary>
    /// <returns>The unit bytes and the extension mode.</returns>
    public static IEnumerable<Func<(byte[] Data, bool Video)>> InvalidUnits()
    {
        yield return static () => ([], false);
        yield return static () => ([ExtendedHeader], true);
        yield return static () => ([ExtendedHeader, 1, 0], true);
        yield return static () => ([0x02, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F], false);
    }

    /// <summary>Gets the unsupported units.</summary>
    /// <returns>The unit bytes and the extension mode.</returns>
    public static IEnumerable<Func<(byte[] Data, bool Video)>> UnsupportedUnits()
    {
        yield return static () => ([ExtendedHeader, 0x08, 0], true);
        yield return static () => ([ExtendedHeader, 0, 0], false);
    }

    /// <summary>Selects set bits by rank without a bit-deposit instruction.</summary>
    /// <param name="available">The available bits.</param>
    /// <param name="rank">The zero-based rank.</param>
    /// <param name="expected">The expected bit index.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0xF0U, 0, 4)]
    [Arguments(0xF0U, 2, 6)]
    [Arguments(0xF0U, 3, 7)]
    [Arguments(0xFFU, 0, 0)]
    public async Task SelectUnused_ReturnsTheBitOfTheGivenRank(uint available, int rank, int expected) =>
        await Assert.That((int)Av1PaletteOrder.SelectUnused(available, rank)).IsEqualTo(expected);

    /// <summary>Decodes a palette symbol past the promoted indices.</summary>
    /// <param name="symbol">The coded symbol.</param>
    /// <param name="expected">The expected palette index.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0, 0x02)]
    [Arguments(1, 0)]
    [Arguments(0x02, 1)]
    [Arguments(0x03, 0x03)]
    public async Task Decode_PromotedAndRemainingIndices_MatchTheOrder(int symbol, int expected)
    {
        var order = new Av1PaletteOrder(0x02, 0b101, 0x02, 0);
        await Assert.That((int)order.Decode(symbol)).IsEqualTo(expected);
    }

    /// <summary>Rejects open bitstream units with missing or invalid headers.</summary>
    /// <param name="data">The unit bytes.</param>
    /// <param name="video">True to allow a base-layer extension.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidUnits))]
    public async Task ReadUnit_InvalidHeader_Throws(byte[] data, bool video) =>
        await Assert.That(() => ReadUnit(data, video)).Throws<InvalidDataException>();

    /// <summary>Rejects extensions for layers other than the base layer.</summary>
    /// <param name="data">The unit bytes.</param>
    /// <param name="video">True to allow a base-layer extension.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedUnits))]
    public async Task ReadUnit_UnsupportedExtension_Throws(byte[] data, bool video) =>
        await Assert.That(() => ReadUnit(data, video)).Throws<NotSupportedException>();

    /// <summary>Accepts a base-layer extension when reading video units.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ReadVideo_BaseLayerExtension_ReturnsThePayload()
    {
        var length = ReadUnit([ExtendedHeader, 0, 1, 0xAA], true);
        await Assert.That(length).IsEqualTo(1);
    }

    /// <summary>Expands palette indices into a luma plane, including the scalar tail and a wider stride.</summary>
    /// <param name="width">The visible width.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(5)]
    [Arguments(20)]
    [Arguments(32)]
    public async Task WriteLuma_Indices_MapToPaletteValues(int width)
    {
        const int Height = 3;
        const int Padding = 4;
        var map = new byte[width * Height];
        for (var index = 0; index < map.Length; index++)
        {
            map[index] = (byte)(index % 0x03);
        }

        byte[] palette = [First, Second, Third];
        var target = new Av1RasterTarget(new(width, Height), new(width, Height), width + Padding);
        var destination = new byte[(width + Padding) * Height];
        Images.Avif.Av1PalettePixels.WriteLuma(map, width, target, palette, destination, CancellationToken.None);
        var matches = true;
        for (var row = 0; row < Height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                matches &= destination[(row * (width + Padding)) + column] == palette[map[(row * width) + column]];
            }
        }

        await Assert.That(matches).IsTrue();
    }

    /// <summary>Rejects an unsplit block request when the padded frame is not square-partitioned.</summary>
    /// <param name="fill">The byte value of the arithmetic-coded tile.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments(byte.MaxValue)]
    public async Task Decode_AsymmetricOrSplitBlock_Throws(byte fill) =>
        await Assert.That(() => DecodeBlock(new(SmallBlock, TallBlock), fill)).Throws<NotSupportedException>();

    /// <summary>Rejects a split square partition.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_SplitSquarePartition_Throws() =>
        await Assert.That(static () => DecodeBlock(new(SmallBlock, SmallBlock), byte.MaxValue)).Throws<NotSupportedException>();

    /// <summary>Rejects a block that signals recursive intra filtering.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task CheckFilterIntra_FilterFlagSet_Throws() =>
        await Assert.That(static () => CheckFilter(SmallBlock, true, byte.MaxValue)).Throws<NotSupportedException>();

    /// <summary>Accepts blocks that cannot or do not signal recursive intra filtering.</summary>
    /// <param name="size">The block size.</param>
    /// <param name="enabled">Whether the sequence allows filter-intra.</param>
    /// <param name="fill">The byte value of the arithmetic-coded tile.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(SmallBlock, false, byte.MaxValue)]
    [Arguments(64, true, byte.MaxValue)]
    [Arguments(SmallBlock, true, (byte)0)]
    public async Task CheckFilterIntra_NoFilterSignal_Succeeds(int size, bool enabled, byte fill) =>
        await Assert.That(() => CheckFilter(size, enabled, fill)).ThrowsNothing();

    /// <summary>Fills only the visible rows when the canvas is wider than the tile.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task FillUniform_WiderCanvas_LeavesTheGapUntouched()
    {
        const int Stride = 6;
        var output = new byte[Stride * 0x02];
        var target = new Av1RasterTarget(new(0x03, 0x02), new(0x03, 0x02), Stride);
        Av1StillBlock.FillUniform<byte>(output, target, 0x7F, CancellationToken.None);
        await Assert.That(output.AsSpan().SequenceEqual(ExpectedFill)).IsTrue();
    }

    /// <summary>Reads transform depths and coefficient contexts for every block size and quantizer bucket.</summary>
    /// <param name="blockSize">The square block size.</param>
    /// <param name="quantizer">The base quantizer index.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(8, 1)]
    [Arguments(16, 10)]
    [Arguments(32, 50)]
    [Arguments(64, HighBucketQuantizer)]
    [Arguments(16, 200)]
    public async Task Check_SkippedBlock_ReadsTheTransformDepth(int blockSize, int quantizer) =>
        await Assert.That(() => CheckResidual(blockSize, quantizer, true)).ThrowsNothing();

    /// <summary>Rejects an all-zero tile that signals coefficients for each quantizer bucket.</summary>
    /// <param name="quantizer">The base quantizer index.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(50)]
    [Arguments(HighBucketQuantizer)]
    [Arguments(200)]
    public async Task Check_CodedBlock_RejectsNonzeroCoefficients(int quantizer) =>
        await Assert.That(() => CheckResidual(SmallBlock, quantizer, false)).Throws<NotSupportedException>();

    /// <summary>Rejects item location fields that are not zero, four or eight bytes wide.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ReadVariable_UnsupportedWidth_Throws() =>
        await Assert.That(static () => ReadWidth(0x02)).Throws<InvalidDataException>();

    /// <summary>Reads zero-, four- and eight-byte location fields.</summary>
    /// <param name="width">The field width.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(4)]
    [Arguments(8)]
    public async Task ReadVariable_SupportedWidths_Read(int width) =>
        await Assert.That(ReadWidth(width)).IsEqualTo(width == 0 ? 0UL : 1UL);

    /// <summary>Rejects dimensions beyond the grid reference limits.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(AvifGridLayout.TileSide * 0x101, 1)]
    [Arguments(1, AvifGridLayout.TileSide * 0x101)]
    [Arguments(AvifGridLayout.TileSide * 0x100, AvifGridLayout.TileSide * 0x100)]
    public async Task Create_TooManyTiles_Throws(int width, int height) =>
        await Assert.That(() => AvifGridLayout.Create(new(width, height))).Throws<NotSupportedException>();

    /// <summary>Reads a grid descriptor with 32-bit dimensions.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Read_WideDimensions_ReturnsTheLayout()
    {
        const int Wide = 70_000;
        byte[] descriptor = [0, 1, 0, 0, 0, 1, 0x11, 0x70, 0, 0, 0, 0x40];
        await Assert.That(AvifGridLayout.Read(descriptor)).IsEqualTo(new(new(Wide, AvifGridLayout.TileSide), 1, 1));
    }

    /// <summary>Round-trips a uniform white image, whose palette entry is moved below the maximum.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Encode_UniformWhite_RoundTrips(CancellationToken cancellationToken)
    {
        var pixels = new byte[SmallBlock * SmallBlock * ImageSize.PixelBytes];
        pixels.AsSpan().Fill(byte.MaxValue);
        var writer = new System.Buffers.ArrayBufferWriter<byte>();
        AvifEncoder.Encode(pixels, new(SmallBlock, SmallBlock), writer, cancellationToken);
        var decoded = new byte[pixels.Length];
        _ = AvifImages.Decode(writer.WrittenSpan, decoded, cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Rejects a copy whose destination overlaps the source.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task CopyPrimaryAv1_OverlappingBuffers_Throws() =>
        await Assert.That(CopyOverlapping).Throws<ArgumentException>();

    /// <summary>Copies with overlapping source and destination.</summary>
    private static void CopyOverlapping()
    {
        var buffer = new byte[TileBytes * BufferParts];
        _ = AvifImages.CopyPrimaryAv1(buffer.AsSpan(0, TileBytes * 0x02), buffer.AsSpan(TileBytes), CancellationToken.None);
    }

    /// <summary>Reads one location field.</summary>
    /// <param name="width">The field width.</param>
    /// <returns>The value.</returns>
    private static ulong ReadWidth(int width)
    {
        byte[] data = [0, 0, 0, 0, 0, 0, 0, 1];
        var fields = new AvifFields(width == sizeof(uint) ? data.AsSpan(sizeof(uint)) : data);
        return fields.ReadVariable(width);
    }

    /// <summary>Reads one open bitstream unit.</summary>
    /// <param name="data">The unit bytes.</param>
    /// <param name="video">True to allow a base-layer extension.</param>
    /// <returns>The payload length.</returns>
    private static int ReadUnit(byte[] data, bool video) =>
        (video ? Av1OpenBitstreamUnit.ReadVideo(data, out _, out _) : Av1OpenBitstreamUnit.Read(data, out _, out _)).Length;

    /// <summary>Decodes a tile with the given padded frame size.</summary>
    /// <param name="padded">The padded frame size.</param>
    /// <param name="fill">The byte value of the tile.</param>
    private static void DecodeBlock(ImageSize padded, byte fill)
    {
        var tile = new byte[TileBytes];
        tile.AsSpan().Fill(fill);
        var target = new Av1RasterTarget(padded, padded, padded.Width);
        var frame = new Av1StillFrame(0, 0, false, false, false);
        var layout = new Av1TileDecode(padded, target, frame, true) { NativeLuma = true };
        Av1StillBlock.Decode(tile, in layout, new byte[padded.Width * padded.Height], CancellationToken.None);
    }

    /// <summary>Reads the filter-intra flag.</summary>
    /// <param name="size">The block size.</param>
    /// <param name="enabled">Whether the sequence allows filter-intra.</param>
    /// <param name="fill">The byte value of the tile.</param>
    private static void CheckFilter(int size, bool enabled, byte fill)
    {
        var tile = new byte[TileBytes];
        tile.AsSpan().Fill(fill);
        var symbols = new Av1SymbolReader(tile, false);
        Av1StillBlock.CheckFilterIntra(ref symbols, size, enabled);
    }

    /// <summary>Reads the transform size of a skipped block.</summary>
    /// <param name="blockSize">The square block size.</param>
    /// <param name="quantizer">The base quantizer index.</param>
    /// <param name="skip">Whether the block skips its residual.</param>
    private static void CheckResidual(int blockSize, int quantizer, bool skip)
    {
        var symbols = new Av1SymbolReader(new byte[TileBytes], false);
        var frame = new Av1StillFrame(0, quantizer, true, false, false);
        Av1ZeroResidual.Check(ref symbols, frame, new(blockSize, blockSize), blockSize, skip);
    }
}
