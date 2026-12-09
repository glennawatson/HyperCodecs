// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XR codestream signature, image header, window and feature checks.</summary>
public sealed class JpegXrHeaderTests
{
    /// <summary>The flag that selects short dimensions.</summary>
    private const uint ShortFlag = 0x0080;

    /// <summary>The flag that signals explicit tile counts.</summary>
    private const uint TilingFlag = 0x8000;

    /// <summary>The flag that signals a crop window.</summary>
    private const uint WindowingFlag = 0x0020;

    /// <summary>The flag that selects frequency packets.</summary>
    private const uint FrequencyFlag = 0x4000;

    /// <summary>The flag that signals a tile index.</summary>
    private const uint IndexFlag = 0x0400;

    /// <summary>The overlap filtering bits.</summary>
    private const uint OverlapFlag = 0x0100;

    /// <summary>The flag that signals an alpha plane.</summary>
    private const uint AlphaFlag = 0x0001;

    /// <summary>The width of the flags field.</summary>
    private const int FlagBits = 16;

    /// <summary>The width of the format byte.</summary>
    private const int FormatBits = 8;

    /// <summary>The width of a window margin.</summary>
    private const int MarginBits = 6;

    /// <summary>The width of a long dimension.</summary>
    private const int LongDimensionBits = 32;

    /// <summary>The width of the tile count.</summary>
    private const int TileCountBits = 24;

    /// <summary>The format byte of an 8-bit RGB image.</summary>
    private const uint RedGreenBlueFormat = 0x71;

    /// <summary>The colour code of an RGB image.</summary>
    private const uint RedGreenBlue = 7;

    /// <summary>The colour code of a grayscale image.</summary>
    private const uint Gray = 0;

    /// <summary>The depth code of an 8-bit image.</summary>
    private const uint ByteDepth = 1;

    /// <summary>The width of the dimensions of the test image.</summary>
    private const int Edge = 16;

    /// <summary>A margin that does not leave whole macroblocks.</summary>
    private const uint BadMargin = 1;

    /// <summary>A stored dimension that is too large to represent.</summary>
    private const uint HugeDimension = uint.MaxValue;

    /// <summary>The stored form of the test edge, minus one.</summary>
    private const uint StoredEdge = Edge - 1;

    /// <summary>A colour code that is neither gray nor RGB.</summary>
    private const uint Cmyk = 6;

    /// <summary>A depth code that is not eight bits.</summary>
    private const uint SixteenBitDepth = 4;

    /// <summary>The offset of the version byte.</summary>
    private const int VersionOffset = 8;

    /// <summary>A version byte for an unknown version.</summary>
    private const byte FutureVersion = 0x21;

    /// <summary>The version byte of the supported version.</summary>
    private const byte SupportedVersion = 0x11;

    /// <summary>Gets the raw signature.</summary>
    private static ReadOnlySpan<byte> Signature => "WMPHOTO\0"u8;

    /// <summary>Recognises the signature.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Matches_SignatureOrOtherBytes_ReportsTheSignature()
    {
        await Assert.That(JpegXrHeader.Matches(Signature)).IsTrue();
        await Assert.That(JpegXrHeader.Matches("WMPHOTX\0"u8)).IsFalse();
    }

    /// <summary>Rejects a signature with no version byte.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Open_SignatureOnly_ThrowsInvalidData()
    {
        var source = Signature.ToArray();
        await Assert.That(() => Open(source)).Throws<InvalidDataException>();
        await Assert.That(static () => Open([])).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a version other than the supported one.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Open_UnknownVersion_ThrowsNotSupported()
    {
        var source = Codestream(SupportedVersion);
        source[VersionOffset] = FutureVersion;
        await Assert.That(() => Open(source)).Throws<NotSupportedException>();
        source[VersionOffset] = SupportedVersion;
        await Assert.That(() => Open(source)).ThrowsNothing();
    }

    /// <summary>Reads short and long dimensions.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_ShortAndLongDimensions_ReturnsTheStoredSize()
    {
        var shortBits = new MostSignificantBitSequence().Write(ShortFlag, FlagBits).Write(RedGreenBlueFormat, FormatBits)
            .Write(StoredEdge, FlagBits).Write(StoredEdge, FlagBits);
        var longBits = new MostSignificantBitSequence().Write(0, FlagBits).Write(RedGreenBlueFormat, FormatBits)
            .Write(StoredEdge, LongDimensionBits).Write(StoredEdge, LongDimensionBits);
        var shortHeader = ReadHeader(shortBits);
        await Assert.That(shortHeader.Size).IsEqualTo(new(Edge, Edge));
        await Assert.That(shortHeader.Colour).IsEqualTo(RedGreenBlue);
        await Assert.That(shortHeader.Depth).IsEqualTo(ByteDepth);
        await Assert.That(ReadHeader(longBits).Size).IsEqualTo(new(Edge, Edge));
    }

    /// <summary>Rejects truncated and oversized dimensions.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_TruncatedOrHugeDimensions_ThrowsInvalidData()
    {
        var truncated = new MostSignificantBitSequence().Write(ShortFlag, FlagBits).Write(RedGreenBlueFormat, FormatBits);
        var huge = new MostSignificantBitSequence().Write(0, FlagBits).Write(RedGreenBlueFormat, FormatBits)
            .Write(HugeDimension, LongDimensionBits).Write(HugeDimension, LongDimensionBits);
        await Assert.That(() => ReadHeader(truncated)).Throws<InvalidDataException>();
        await Assert.That(() => ReadHeader(huge)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts a tile count of zero and reads the crop margins.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadWindow_ZeroTileCountAndMargins_ReturnsTheGrid()
    {
        var bits = new MostSignificantBitSequence().Write(0, TileCountBits).Write(0, MarginBits).Write(0, MarginBits)
            .Write(0, MarginBits).Write(0, MarginBits);
        var window = ReadWindow(bits, TilingFlag | WindowingFlag);
        await Assert.That(window).IsEqualTo(new(0, 0, 1, 1));
        var untiled = ReadWindow(new(), 0);
        await Assert.That(untiled).IsEqualTo(new(0, 0, 1, 1));
    }

    /// <summary>Rejects several tiles.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadWindow_MultipleTiles_ThrowsNotSupported()
    {
        var bits = new MostSignificantBitSequence().Write(1, TileCountBits);
        await Assert.That(() => ReadWindow(bits, TilingFlag)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects margins that do not align to the macroblock grid.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task ReadWindow_UnalignedMargins_ThrowsInvalidData()
    {
        var bits = new MostSignificantBitSequence().Write(0, MarginBits).Write(0, MarginBits).Write(BadMargin, MarginBits).Write(0, MarginBits);
        await Assert.That(() => ReadWindow(bits, WindowingFlag)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects features the reconstruction does not support.</summary>
    /// <param name="colour">The colour code.</param>
    /// <param name="depth">The depth code.</param>
    /// <param name="flags">The header flags.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(RedGreenBlue, SixteenBitDepth, 0U)]
    [Arguments(Cmyk, ByteDepth, 0U)]
    [Arguments(RedGreenBlue, ByteDepth, OverlapFlag)]
    [Arguments(Gray, ByteDepth, AlphaFlag)]
    public async Task CheckDecodeFeatures_UnsupportedFormat_ThrowsNotSupported(uint colour, uint depth, uint flags)
    {
        var header = new JpegXrImageHeader(new(Edge, Edge), JpegXrOrientation.Identity, colour, depth, flags);
        await Assert.That(() => JpegXrHeader.CheckDecodeFeatures(header)).Throws<NotSupportedException>();
    }

    /// <summary>Requires a tile index for frequency packets.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task CheckDecodeFeatures_FrequencyWithoutIndex_ThrowsInvalidData()
    {
        var missing = new JpegXrImageHeader(new(Edge, Edge), JpegXrOrientation.Identity, RedGreenBlue, ByteDepth, FrequencyFlag);
        var present = missing with { Flags = FrequencyFlag | IndexFlag };
        await Assert.That(() => JpegXrHeader.CheckDecodeFeatures(missing)).Throws<InvalidDataException>();
        await Assert.That(() => JpegXrHeader.CheckDecodeFeatures(present)).ThrowsNothing();
    }

    /// <summary>Builds a codestream that only holds the signature and a version byte.</summary>
    /// <param name="version">The version byte.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Codestream(byte version) => [.. Signature, version];

    /// <summary>Opens the signature and version.</summary>
    /// <param name="source">The codestream.</param>
    private static void Open(byte[] source) => _ = JpegXrHeader.Open(source);

    /// <summary>Reads the image header from the bits.</summary>
    /// <param name="bits">The header bits.</param>
    /// <returns>The header.</returns>
    private static JpegXrImageHeader ReadHeader(MostSignificantBitSequence bits)
    {
        var data = bits.ToArray();
        var reader = new MostSignificantBitReader(data);
        return JpegXrHeader.Read(ref reader);
    }

    /// <summary>Reads the window from the bits.</summary>
    /// <param name="bits">The window bits.</param>
    /// <param name="flags">The image header flags.</param>
    /// <returns>The window.</returns>
    private static JpegXrWindow ReadWindow(MostSignificantBitSequence bits, uint flags)
    {
        var data = bits.ToArray();
        var reader = new MostSignificantBitReader(data);
        var header = new JpegXrImageHeader(new(Edge, Edge), JpegXrOrientation.Identity, RedGreenBlue, ByteDepth, flags);
        return JpegXrHeader.ReadWindow(ref reader, header);
    }
}
