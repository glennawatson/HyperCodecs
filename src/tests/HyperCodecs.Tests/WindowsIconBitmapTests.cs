// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.WindowsIcons;

namespace HyperCodecs.Tests;

/// <summary>Decodes hand-built Windows image bitmaps with bitfield, indexed and damaged layouts.</summary>
public sealed class WindowsIconBitmapTests
{
    /// <summary>The visible width and height of every test bitmap.</summary>
    private const int Side = 2;

    /// <summary>The stored height of a top-down bitmap with an AND mask.</summary>
    private const int TopDownHeight = -(Side * 2);

    /// <summary>The stored height of a bottom-up bitmap with an AND mask.</summary>
    private const int BottomUpHeight = Side * 2;

    /// <summary>The length of the BITMAPINFOHEADER.</summary>
    private const int InfoLength = 0x28;

    /// <summary>The offset of the width field.</summary>
    private const int WidthOffset = 4;

    /// <summary>The offset of the height field.</summary>
    private const int HeightOffset = 8;

    /// <summary>The offset of the plane count.</summary>
    private const int PlanesOffset = 0x0C;

    /// <summary>The offset of the bit depth.</summary>
    private const int DepthOffset = 0x0E;

    /// <summary>The offset of the compression field.</summary>
    private const int CompressionOffset = 0x10;

    /// <summary>The offset of the palette size field.</summary>
    private const int ColorsOffset = 0x20;

    /// <summary>The length of a version 2 header.</summary>
    private const int VersionTwoLength = 0x34;

    /// <summary>The length of a version 3 header.</summary>
    private const int VersionThreeLength = 0x38;

    /// <summary>The BI_BITFIELDS compression value.</summary>
    private const uint Bitfields = 3;

    /// <summary>The BI_ALPHABITFIELDS compression value.</summary>
    private const uint AlphaBitfields = 6;

    /// <summary>The number of AND mask bytes for a two-by-two bitmap.</summary>
    private const int MaskBytes = 8;

    /// <summary>The 8-bit red mask of a 32-bit pixel.</summary>
    private const uint Red32 = 0x00FF0000;

    /// <summary>The 8-bit green mask of a 32-bit pixel.</summary>
    private const uint Green32 = 0x0000FF00;

    /// <summary>The 8-bit blue mask of a 32-bit pixel.</summary>
    private const uint Blue32 = 0x000000FF;

    /// <summary>The 8-bit alpha mask of a 32-bit pixel.</summary>
    private const uint Alpha32 = 0xFF000000;

    /// <summary>The expected output of the opaque four-color images.</summary>
    private static readonly byte[] OpaqueColors =
    [
        0xFF, 0, 0, 0xFF, 0, 0xFF, 0, 0xFF,
        0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
    ];

    /// <summary>The expected output of the images with stored alpha.</summary>
    private static readonly byte[] AlphaColors =
    [
        0xFF, 0, 0, 0x80, 0, 0xFF, 0, 0xFF,
        0, 0, 0xFF, 0x40, 0xFF, 0xFF, 0xFF, 0,
    ];

    /// <summary>Scales 5-6-5 channels and applies a mask that hides the second pixel.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_Rgb565Bitfields_ScalesChannelsAndAppliesTheMask()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x10, Bitfields, 0, Le(0xF800, 0x07E0, 0x001F), Words(0xF800, 0x07E0, 0x001F, 0xFFFF), [0x40, 0, 0, 0, 0, 0, 0, 0]);
        byte[] expected = [0xFF, 0, 0, 0xFF, 0, 0xFF, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        await Assert.That(Decode(dib).AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Uses the implicit 5-5-5 layout of an uncompressed 16-bit bitmap.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_Rgb555Uncompressed_UsesTheImplicitMasks()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x10, 0, 0, [], Words(0x7C00, 0x03E0, 0x001F, 0x7FFF), new byte[MaskBytes]);
        await Assert.That(Decode(dib).AsSpan().SequenceEqual(OpaqueColors)).IsTrue();
    }

    /// <summary>Reads 32-bit bitfields without an alpha mask.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_ThirtyTwoBitBitfields_ReadsEachWord()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x20, Bitfields, 0, Le(Red32, Green32, Blue32), Le(Red32, Green32, Blue32, 0x00FFFFFF), new byte[MaskBytes]);
        await Assert.That(Decode(dib).AsSpan().SequenceEqual(OpaqueColors)).IsTrue();
    }

    /// <summary>Reads stored alpha from an alpha-bitfields bitmap that omits the AND mask.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_AlphaBitfields_UsesTheAlphaMask()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x20, AlphaBitfields, 0, Le(Red32, Green32, Blue32, Alpha32), Le(0x80FF0000, 0xFF00FF00, 0x400000FF, 0x00FFFFFF));
        await Assert.That(Decode(dib).AsSpan().SequenceEqual(AlphaColors)).IsTrue();
    }

    /// <summary>Reads the alpha mask stored inside a version 3 header.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_VersionThreeHeader_UsesTheInlineAlphaMask()
    {
        var dib = Dib(VersionThreeLength, TopDownHeight, 0x20, Bitfields, 0, Le(Red32, Green32, Blue32, Alpha32), Le(0x80FF0000, 0xFF00FF00, 0x400000FF, 0x00FFFFFF));
        await Assert.That(Decode(dib).AsSpan().SequenceEqual(AlphaColors)).IsTrue();
    }

    /// <summary>Reads RGB masks stored inside a version 2 header.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_VersionTwoHeader_UsesTheInlineMasks()
    {
        var dib = Dib(VersionTwoLength, TopDownHeight, 0x20, Bitfields, 0, Le(Red32, Green32, Blue32), Le(Red32, Green32, Blue32, 0x00FFFFFF), new byte[MaskBytes]);
        await Assert.That(Decode(dib).AsSpan().SequenceEqual(OpaqueColors)).IsTrue();
    }

    /// <summary>Reads a 16-bit alpha-bitfields bitmap without an AND mask.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_SixteenBitAlphaBitfields_UsesTheAlphaMask()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x10, AlphaBitfields, 0, Le(0x0F00, 0x00F0, 0x000F, 0xF000), Words(0xFF00, 0xF0F0, 0xF00F, 0x0000));
        byte[] expected = [0xFF, 0, 0, 0xFF, 0, 0xFF, 0, 0xFF, 0, 0, 0xFF, 0xFF, 0, 0, 0, 0];
        await Assert.That(Decode(dib).AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Flips a bottom-up 24-bit bitmap while reordering its channels.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_BottomUpTwentyFourBit_FlipsRowsAndSwapsChannels()
    {
        byte[] pixels = [0, 0, 0xFF, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0xFF, 0xFF, 0xFF, 0, 0];
        var dib = Dib(InfoLength, BottomUpHeight, 0x18, 0, 0, [], pixels, new byte[MaskBytes]);
        byte[] expected = [0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0xFF, 0, 0xFF, 0, 0xFF];
        await Assert.That(Decode(dib).AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects a 16-bit bitfields bitmap that has neither alpha nor an AND mask.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_SixteenBitWithoutMask_Throws()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x10, Bitfields, 0, Le(0xF800, 0x07E0, 0x001F), Words(0, 0, 0, 0));
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an AND mask that is cut short.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_PartialMask_Throws()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x18, 0, 0, [], new byte[MaskBytes * 0x02], [0, 0, 0]);
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a transparent 32-bit bitmap that has no AND mask to supply alpha.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_ZeroAlphaWithoutMask_Throws()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x20, 0, 0, [], new byte[MaskBytes * 0x02]);
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects alpha masks inside a version 2 header, which has no room for them.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_VersionTwoWithAlphaBitfields_Throws()
    {
        var dib = Dib(VersionTwoLength, TopDownHeight, 0x20, AlphaBitfields, 0, Le(Red32, Green32, Blue32, Alpha32), new byte[MaskBytes * 0x02]);
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects channel masks that run past the payload.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_TruncatedMasks_Throws()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x20, Bitfields, 0, Le(Red32), []);
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an index beyond the declared palette.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_IndexPastPalette_Throws()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x04, 0, 0x02, [], Le(0xFF, 0xFFFFFF), [0x50, 0, 0, 0, 0, 0, 0, 0], new byte[MaskBytes]);
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a bitmap whose color rows are shorter than the dimensions require.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_TruncatedPixels_Throws()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x08, 0, 1, [], Le(0), [0, 0]);
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects depth and compression pairs outside the supported set.</summary>
    /// <param name="depth">The bit depth.</param>
    /// <param name="compression">The compression field.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x18, 3U)]
    [Arguments(0x08, 2U)]
    [Arguments(0x05, 0U)]
    [Arguments(0x10, 1U)]
    [Arguments(0x20, 4U)]
    [Arguments(0x18, 6U)]
    [Arguments(0x08, 6U)]
    [Arguments(0x08, 3U)]
    public async Task Decode_UnsupportedEncoding_Throws(int depth, uint compression)
    {
        var dib = Dib(InfoLength, TopDownHeight, depth, compression, 0, Le(Red32, Green32, Blue32), new byte[MaskBytes * 0x10]);
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes indexed bitmaps whose colour count field is zero, meaning the full palette.</summary>
    /// <param name="depth">The bit depth.</param>
    /// <param name="entries">The number of palette entries.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1, 0x02)]
    [Arguments(0x04, 0x10)]
    [Arguments(0x08, 0x100)]
    public async Task Decode_IndexedWithFullPalette_Decodes(int depth, int entries)
    {
        var dib = Dib(InfoLength, TopDownHeight, depth, 0, 0, [], Le(new uint[entries]), new byte[MaskBytes * 0x10]);
        await Assert.That(Decode(dib).Length).IsEqualTo(Side * Side * 0x04);
    }

    /// <summary>Rejects a payload that cannot hold a header.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_TruncatedHeader_Throws() =>
        await Assert.That(static () => Decode(new byte[InfoLength - 1])).Throws<InvalidDataException>();

    /// <summary>Rejects header lengths that are not defined for bitmap headers.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_UnknownHeaderLength_Throws()
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x18, 0, 0, [], new byte[MaskBytes * 0x04]);
        BinaryPrimitives.WriteInt32LittleEndian(dib, InfoLength + WidthOffset);
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects bitmaps whose width or plane count disagree with the directory.</summary>
    /// <param name="width">The stored width.</param>
    /// <param name="planes">The stored plane count.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(Side + 1, 1)]
    [Arguments(Side, 0x02)]
    public async Task Decode_DisagreeingDimensions_Throws(int width, int planes)
    {
        var dib = Dib(InfoLength, TopDownHeight, 0x18, 0, 0, [], new byte[MaskBytes * 0x04]);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(WidthOffset), width);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(PlanesOffset), (ushort)planes);
        await Assert.That(() => Decode(dib)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid channel masks.</summary>
    /// <param name="red">The red mask.</param>
    /// <param name="green">The green mask.</param>
    /// <param name="blue">The blue mask.</param>
    /// <param name="alpha">The alpha mask.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0U, 0x07E0U, 0x001FU, 0U)]
    [Arguments(0xF81FU, 0x07E0U, 0x0001U, 0U)]
    [Arguments(0x10000U, 0x07E0U, 0x001FU, 0U)]
    [Arguments(0xF800U, 0x0FE0U, 0x001FU, 0U)]
    [Arguments(0xF000U, 0x07E0U, 0x001FU, 0x0A00U)]
    public async Task ReadChannels_InvalidMasks_Throw(uint red, uint green, uint blue, uint alpha) =>
        await Assert.That(() => WindowsIconChannels.Read(Le(red, green, blue, alpha), 0x10, true)).Throws<InvalidDataException>();

    /// <summary>Decodes a bitmap into a fresh output buffer.</summary>
    /// <param name="dib">The bitmap payload.</param>
    /// <returns>The RGBA pixels.</returns>
    private static byte[] Decode(byte[] dib)
    {
        var output = new byte[Side * Side * ImageSize.PixelBytes];
        _ = WindowsIconBitmap.Decode(dib, new(Side, Side), output, CancellationToken.None);
        return output;
    }

    /// <summary>Writes little-endian words.</summary>
    /// <param name="values">The words.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Le(params uint[] values)
    {
        var bytes = new byte[values.Length * sizeof(uint)];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(index * sizeof(uint)), values[index]);
        }

        return bytes;
    }

    /// <summary>Writes little-endian half words.</summary>
    /// <param name="values">The half words.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Words(params ushort[] values)
    {
        var bytes = new byte[values.Length * sizeof(ushort)];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(index * sizeof(ushort)), values[index]);
        }

        return bytes;
    }

    /// <summary>Assembles a bitmap payload.</summary>
    /// <param name="headerLength">The declared header length.</param>
    /// <param name="height">The stored height, including the AND mask rows.</param>
    /// <param name="depth">The bit depth.</param>
    /// <param name="compression">The compression field.</param>
    /// <param name="colors">The palette size field.</param>
    /// <param name="masks">The channel masks stored at the end of the information header.</param>
    /// <param name="rest">The palette, pixels and opacity mask.</param>
    /// <returns>The payload.</returns>
    private static byte[] Dib(int headerLength, int height, int depth, uint compression, uint colors, byte[] masks, params byte[][] rest)
    {
        var bytes = new List<byte>(new byte[Math.Max(headerLength, InfoLength + masks.Length)]);
        var header = new byte[bytes.Count];
        BinaryPrimitives.WriteInt32LittleEndian(header, headerLength);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(WidthOffset), Side);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(HeightOffset), height);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(PlanesOffset), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(DepthOffset), (ushort)depth);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(CompressionOffset), compression);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(ColorsOffset), colors);
        masks.CopyTo(header.AsSpan(InfoLength));
        bytes.Clear();
        bytes.AddRange(header);
        foreach (var part in rest)
        {
            bytes.AddRange(part);
        }

        return [.. bytes];
    }
}
