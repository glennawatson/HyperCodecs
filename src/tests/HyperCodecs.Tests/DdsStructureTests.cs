// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Dds;

namespace HyperCodecs.Tests;

/// <summary>Checks DDS header validation, storage selection, pixel masks and premultiplied alpha.</summary>
public sealed class DdsStructureTests
{
    /// <summary>The offset of the DDS_HEADER_DXT10 extension.</summary>
    private const int Extension = DdsTestFiles.LegacyPayloadOffset;

    /// <summary>The offset of the pixel format size field.</summary>
    private const int FormatSize = 76;

    /// <summary>The offset of the mip count.</summary>
    private const int Levels = 28;

    /// <summary>The offset of the depth.</summary>
    private const int Depth = 24;

    /// <summary>The offset of the second capability word.</summary>
    private const int Capabilities2 = 112;

    /// <summary>The offset of the height.</summary>
    private const int HeightField = 12;

    /// <summary>The offset of the width.</summary>
    private const int WidthField = 16;

    /// <summary>The bytes of a four-by-four block image of 8-bit pixels.</summary>
    private const int Pixels4 = 16 * ImageSize.PixelBytes;

    /// <summary>The DXGI format value of BC1.</summary>
    private const uint Bc1 = 71;

    /// <summary>The alpha convention that marks a texture opaque.</summary>
    private const uint OpaqueMode = 3;

    /// <summary>The digit of an all-zero hexadecimal payload.</summary>
    private const char Zero = (char)0x30;

    /// <summary>The hexadecimal bytes of an all-zero eight-byte block.</summary>
    private const string EmptyBlock = "0000000000000000";

    /// <summary>A 24-bit red-green-blue DDS_PIXELFORMAT.</summary>
    private const string RedGreenBlue24 = "20000000400000000000000018000000FF00000000FF00000000FF0000000000";

    /// <summary>A 24-bit blue-green-red DDS_PIXELFORMAT.</summary>
    private const string BlueGreenRed24Format = "200000004000000000000000180000000000FF0000FF0000FF00000000000000";

    /// <summary>The flag for a luminance layout.</summary>
    private const uint LuminanceFlag = 0x20000;

    /// <summary>The flag for alpha-only pixels.</summary>
    private const uint AlphaOnlyFlag = 0x2;

    /// <summary>The flag that says an alpha mask is present.</summary>
    private const uint AlphaPixelsFlag = 0x1;

    /// <summary>The flag for mask-based color.</summary>
    private const uint ColorFlag = 0x40;

    /// <summary>Gets the pixel decoded from the 24-bit red-green-blue payload.</summary>
    private static ReadOnlySpan<byte> OpaqueRedGreenBlue => [1, 0x02, 0x03, byte.MaxValue];

    /// <summary>Gets the pixel decoded from the aligned lower level.</summary>
    private static ReadOnlySpan<byte> OpaqueBlueGreenRed => [0x0C, 0x0B, 0x0A, byte.MaxValue];

    /// <summary>Gets every defined DXGI format.</summary>
    /// <returns>The formats.</returns>
    public static IEnumerable<Func<int>> DefinedFormats() => Enum.GetValues<DdsDxgi>().Select(static format => (Func<int>)(() => (int)format));

    /// <summary>Decodes DXGI formats that the sample tests do not reach.</summary>
    /// <param name="dxgi">The DXGI format.</param>
    /// <param name="bytes">The payload size.</param>
    /// <param name="alpha">The alpha convention.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(29U, 4, 1U)]
    [Arguments(91U, 4, 1U)]
    [Arguments(93U, 4, 1U)]
    [Arguments(Bc1, 8, 1U)]
    [Arguments(Bc1, 8, OpaqueMode)]
    [Arguments(72U, 8, 1U)]
    [Arguments(74U, 16, 1U)]
    [Arguments(75U, 16, 1U)]
    [Arguments(77U, 16, 1U)]
    [Arguments(78U, 16, 1U)]
    [Arguments(80U, 8, 1U)]
    [Arguments(81U, 8, 1U)]
    [Arguments(83U, 16, 1U)]
    [Arguments(84U, 16, 1U)]
    [Arguments(98U, 16, 1U)]
    [Arguments(99U, 16, 1U)]
    public async Task Decode_DxgiFormat_ReturnsTheTextureSize(uint dxgi, int bytes, uint alpha, CancellationToken token)
    {
        ImageSize size = bytes == 0x04 ? new(1, 1) : new(0x04, 0x04);
        var file = DdsTestFiles.FourCharacterCode(size, "DX10"u8, new('0', bytes * 0x02), dxgi, alpha);
        var output = new byte[Pixels4];
        await Assert.That(DdsImages.Decode(file, output, token)).IsEqualTo(size);
    }

    /// <summary>Decodes one packed texel of every typed DXGI layout.</summary>
    /// <param name="dxgi">The DXGI format.</param>
    /// <param name="bytes">The texel size.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(11U, 8)]
    [Arguments(24U, 4)]
    [Arguments(35U, 4)]
    [Arguments(49U, 2)]
    [Arguments(56U, 2)]
    [Arguments(61U, 1)]
    [Arguments(65U, 1)]
    [Arguments(85U, 2)]
    [Arguments(86U, 2)]
    [Arguments(87U, 4)]
    [Arguments(88U, 4)]
    [Arguments(115U, 2)]
    public async Task Decode_PackedDxgiTexel_ReturnsOnePixel(uint dxgi, int bytes, CancellationToken token)
    {
        var file = DdsTestFiles.FourCharacterCode(new(1, 1), "DX10"u8, new(Zero, bytes * 0x02), dxgi, 1);
        await Assert.That(DdsImages.Decode(file, new byte[ImageSize.PixelBytes], token)).IsEqualTo(new(1, 1));
    }

    /// <summary>Restores straight colour from premultiplied blocks for zero, full and partial alpha.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_PremultipliedDxt2_RestoresStraightColour(CancellationToken token)
    {
        const string Block = "F08000000000000000F800F800000000";
        var file = DdsTestFiles.FourCharacterCode(new(0x04, 0x04), "DXT2"u8, Block, 0, 0);
        var output = new byte[Pixels4];
        _ = DdsImages.Decode(file, output, token);
        await Assert.That(output.AsSpan(0, ImageSize.PixelBytes).SequenceEqual(new byte[ImageSize.PixelBytes])).IsTrue();
        await Assert.That(output[ImageSize.PixelBytes + ImageSize.PixelBytes - 1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Decodes premultiplied BC3 so that a fully opaque pixel keeps its colour.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_PremultipliedDxt4_KeepsOpaqueColour(CancellationToken token)
    {
        const string Block = "FFFF00000000000000F800F800000000";
        var file = DdsTestFiles.FourCharacterCode(new(0x04, 0x04), "DXT4"u8, Block, 0, 0);
        var output = new byte[Pixels4];
        _ = DdsImages.Decode(file, output, token);
        await Assert.That(output[0]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects headers with fields that cannot describe a supported texture.</summary>
    /// <param name="field">The header offset to overwrite.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(FormatSize, 0x1FU)]
    [Arguments(Levels, 0x09U)]
    [Arguments(HeightField, 0U)]
    [Arguments(WidthField, 0U)]
    [Arguments(HeightField, 0x80000000U)]
    [Arguments(WidthField, 0x80000000U)]
    public async Task Read_InvalidField_Throws(int field, uint value, CancellationToken token)
    {
        var file = DdsTestFiles.FourCharacterCode(new(0x04, 0x04), "DXT1"u8, EmptyBlock, 0, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(field), value);
        await Assert.That(() => DdsHeader.Read(file, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects cube maps and volume textures.</summary>
    /// <param name="field">The header offset to overwrite.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(Capabilities2, 0x200U)]
    [Arguments(Depth, 0x02U)]
    public async Task Read_CubeOrVolume_Throws(int field, uint value, CancellationToken token)
    {
        var file = DdsTestFiles.FourCharacterCode(new(0x04, 0x04), "DXT1"u8, EmptyBlock, 0, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(field), value);
        await Assert.That(() => DdsHeader.Read(file, token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects DX10 extensions for arrays, cubes, other dimensions and custom alpha.</summary>
    /// <param name="field">The extension offset to overwrite.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x04, 0x02U)]
    [Arguments(0x0C, 0x02U)]
    [Arguments(0x08, 0x04U)]
    [Arguments(0x10, 0x04U)]
    public async Task Read_UnsupportedDx10Extension_Throws(int field, uint value, CancellationToken token)
    {
        var file = DdsTestFiles.FourCharacterCode(new(0x04, 0x04), "DX10"u8, EmptyBlock, Bc1, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(Extension + field), value);
        await Assert.That(() => DdsHeader.Read(file, token)).Throws<NotSupportedException>();
    }

    /// <summary>Maps legacy four-character codes to block formats and alpha conventions.</summary>
    /// <param name="code">The code text.</param>
    /// <param name="block">The expected block format.</param>
    /// <param name="alpha">The expected alpha mode.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments("DXT2", (int)DdsBlockFormat.Bc2, (int)DdsAlphaMode.Premultiplied)]
    [Arguments("DXT4", (int)DdsBlockFormat.Bc3, (int)DdsAlphaMode.Premultiplied)]
    [Arguments("ATI1", (int)DdsBlockFormat.Bc4Unsigned, (int)DdsAlphaMode.Opaque)]
    [Arguments("BC4U", (int)DdsBlockFormat.Bc4Unsigned, (int)DdsAlphaMode.Opaque)]
    [Arguments("BC5S", (int)DdsBlockFormat.Bc5Signed, (int)DdsAlphaMode.Opaque)]
    [Arguments("BC5U", (int)DdsBlockFormat.Bc5Unsigned, (int)DdsAlphaMode.Opaque)]
    [Arguments("ATI2", (int)DdsBlockFormat.Bc5Unsigned, (int)DdsAlphaMode.Opaque)]
    [Arguments("BC4S", (int)DdsBlockFormat.Bc4Signed, (int)DdsAlphaMode.Opaque)]
    [Arguments("DXT1", (int)DdsBlockFormat.Bc1, (int)DdsAlphaMode.Straight)]
    [Arguments("DXT2", (int)DdsBlockFormat.Bc2, (int)DdsAlphaMode.Premultiplied)]
    [Arguments("DXT3", (int)DdsBlockFormat.Bc2, (int)DdsAlphaMode.Straight)]
    [Arguments("DXT4", (int)DdsBlockFormat.Bc3, (int)DdsAlphaMode.Premultiplied)]
    [Arguments("DXT5", (int)DdsBlockFormat.Bc3, (int)DdsAlphaMode.Straight)]
    public async Task FromFourCharacterCode_KnownCode_SelectsTheFormat(string code, int block, int alpha)
    {
        var storage = DdsStorage.FromFourCharacterCode(BinaryPrimitives.ReadUInt32LittleEndian(System.Text.Encoding.ASCII.GetBytes(code)));
        await Assert.That((int)storage.Block).IsEqualTo(block);
        await Assert.That((int)storage.Alpha).IsEqualTo(alpha);
    }

    /// <summary>Rejects unknown four-character codes.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task FromFourCharacterCode_UnknownCode_Throws() =>
        await Assert.That(static () => DdsStorage.FromFourCharacterCode(0x58585858)).Throws<NotSupportedException>();

    /// <summary>Maps every defined DXGI format and both opacity modes.</summary>
    /// <param name="format">The DXGI format.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(DefinedFormats))]
    public async Task FromDxgi_DefinedFormat_IsSupported(int format)
    {
        var straight = DdsStorage.FromDxgi((DdsDxgi)format, DdsAlphaMode.Straight);
        var opaque = DdsStorage.FromDxgi((DdsDxgi)format, DdsAlphaMode.Opaque);
        await Assert.That(straight.IsCompressed == opaque.IsCompressed).IsTrue();
        await Assert.That(straight.IsCompressed || straight.Masks.Bytes > 0).IsTrue();
    }

    /// <summary>Forces every pixel of wide rows opaque, which uses whole vectors.</summary>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Apply_OpaqueWideRows_SetsEveryAlpha(CancellationToken token)
    {
        var pixels = new byte[ImageSize.PixelBytes * 0x0A * 0x02];
        DdsAlpha.Apply(pixels, new(0x0A, 0x02), DdsAlphaMode.Opaque, token);
        var allOpaque = true;
        for (var offset = ImageSize.PixelBytes - 1; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            allOpaque &= pixels[offset] == byte.MaxValue;
        }

        await Assert.That(allOpaque).IsTrue();
    }

    /// <summary>Rejects packed pixel widths that DDS does not define.</summary>
    /// <param name="bits">The bit count.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x01U)]
    [Arguments(0x0CU)]
    [Arguments(0x40U)]
    public async Task ReadMasks_UnsupportedWidth_Throws(uint bits) =>
        await Assert.That(() => DdsPixelFormat.ReadMasks(Format(bits, 0xFF, 0, 0, 0), ColorFlag)).Throws<NotSupportedException>();

    /// <summary>Rejects DXGI formats without an 8-bit channel layout.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task FromDxgi_UnsupportedFormat_Throws() =>
        await Assert.That(static () => DdsStorage.FromDxgi((DdsDxgi)0x3E7, DdsAlphaMode.Straight)).Throws<NotSupportedException>();

    /// <summary>Reports no length for the absence of a block format.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task GetBlockLength_None_IsZero() =>
        await Assert.That(DdsBlockDecoder.GetBlockLength(DdsBlockFormat.None)).IsEqualTo(0);

    /// <summary>Rejects an encoding that is not defined.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task FromEncoding_UndefinedEncoding_Throws() =>
        await Assert.That(static () => DdsWriteFormat.FromEncoding((DdsEncoding)0x63)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Reads alpha-only layouts with and without an explicit mask.</summary>
    /// <param name="alpha">The declared alpha mask.</param>
    /// <param name="expected">The expected mask.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0xFFU, 0xFFUL)]
    [Arguments(0U, 0xFFUL)]
    public async Task ReadMasks_AlphaOnly_FillsTheMask(uint alpha, ulong expected) =>
        await Assert.That(DdsPixelFormat.ReadMasks(Format(0x08, 0, 0, 0, alpha), AlphaOnlyFlag)).IsEqualTo(new(1, 0, 0, 0, expected));

    /// <summary>Reads a luminance layout that repeats the luminance mask.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ReadMasks_Luminance_RepeatsTheChannel() =>
        await Assert.That(DdsPixelFormat.ReadMasks(Format(0x10, 0x00FF, 0, 0, 0xFF00), LuminanceFlag | AlphaPixelsFlag)).IsEqualTo(new(0x02, 0xFF, 0xFF, 0xFF, 0xFF00));

    /// <summary>Rejects layouts with missing, overlapping or invalid masks.</summary>
    /// <param name="bits">The pixel bit count.</param>
    /// <param name="flags">The pixel format flags.</param>
    /// <param name="red">The red or luminance mask.</param>
    /// <param name="green">The green mask.</param>
    /// <param name="blue">The blue mask.</param>
    /// <param name="alpha">The alpha mask.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x10U, LuminanceFlag, 0U, 0U, 0U, 0U)]
    [Arguments(0x10U, LuminanceFlag | AlphaPixelsFlag, 0xFFU, 0U, 0U, 0xFFU)]
    [Arguments(0x10U, ColorFlag, 0U, 0x07E0U, 0x001FU, 0U)]
    [Arguments(0x10U, ColorFlag, 0xF800U, 0U, 0x001FU, 0U)]
    [Arguments(0x10U, ColorFlag, 0xF800U, 0x07E0U, 0U, 0U)]
    [Arguments(0x10U, ColorFlag, 0xF800U, 0x0FE0U, 0x001FU, 0U)]
    [Arguments(0x10U, ColorFlag, 0xF800U, 0x07E0U, 0x07FFU, 0U)]
    [Arguments(0x10U, ColorFlag | AlphaPixelsFlag, 0xF800U, 0x07E0U, 0x001FU, 0x001FU)]
    [Arguments(0x10U, ColorFlag, 0xF81FU, 0x07E0U, 0x0001U, 0U)]
    [Arguments(0x10U, ColorFlag, 0x1F800U, 0x07E0U, 0x001FU, 0U)]
    public async Task ReadMasks_InvalidMasks_Throw(uint bits, uint flags, uint red, uint green, uint blue, uint alpha) =>
        await Assert.That(() => DdsPixelFormat.ReadMasks(Format(bits, red, green, blue, alpha), flags)).Throws<InvalidDataException>();

    /// <summary>Rejects unsupported bit counts and non-color flags.</summary>
    /// <param name="bits">The pixel bit count.</param>
    /// <param name="flags">The pixel format flags.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x0CU, ColorFlag)]
    [Arguments(0x10U, 0U)]
    public async Task ReadMasks_UnsupportedLayout_Throws(uint bits, uint flags) =>
        await Assert.That(() => DdsPixelFormat.ReadMasks(Format(bits, 0xF800, 0x07E0, 0x001F, 0), flags)).Throws<NotSupportedException>();

    /// <summary>Encodes block formats from images with transparent and partly transparent blocks.</summary>
    /// <param name="alpha">The alpha value of the second half of the image.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)0x7F)]
    [Arguments(byte.MaxValue)]
    public async Task Encode_Bc1WithTransparency_RoundTripsTheOpaqueHalf(byte alpha, CancellationToken token)
    {
        var pixels = new byte[Pixels4];
        for (var index = 0; index < 0x10; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            pixels[offset] = 0xC0;
            pixels[offset + 1] = 0x40;
            pixels[offset + 0x02] = 0x20;
            pixels[offset + 0x03] = index < 0x08 ? byte.MaxValue : alpha;
        }

        var writer = new ArrayBufferWriter<byte>();
        DdsImages.Encode(pixels, new(0x04, 0x04), DdsEncoding.Bc1, writer, token);
        var decoded = new byte[Pixels4];
        _ = DdsImages.Decode(writer.WrittenSpan, decoded, token);
        await Assert.That(decoded[ImageSize.PixelBytes - 1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Encodes a block in which every pixel is transparent.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Encode_Bc1FullyTransparent_DecodesToTransparentBlack(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        DdsImages.Encode(new byte[Pixels4], new(0x04, 0x04), DdsEncoding.Bc1, writer, token);
        var decoded = new byte[Pixels4];
        _ = DdsImages.Decode(writer.WrittenSpan, decoded, token);
        await Assert.That(decoded[ImageSize.PixelBytes - 1]).IsEqualTo((byte)0);
    }

    /// <summary>Decodes a 24-bit layout whose channels are not in the common blue-green-red order.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_RedGreenBlue24_UsesTheDeclaredMasks(CancellationToken token)
    {
        var file = DdsTestFiles.Packed(new(1, 1), sizeof(uint), 1, RedGreenBlue24, "01020300");
        var output = new byte[ImageSize.PixelBytes];
        _ = DdsImages.Decode(file, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(OpaqueRedGreenBlue)).IsTrue();
    }

    /// <summary>Selects the double word aligned lower levels when the payload length proves them.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_AlignedLowerLevel_ReadsFromTheAlignedOffset(CancellationToken token)
    {
        const string Top = "000000000000000000000000000000000000000000000000";
        var file = DdsTestFiles.Packed(new(0x03, 0x02), 0x0C, 0x02, BlueGreenRed24Format, $"{Top}0A0B0C00");
        var output = new byte[ImageSize.PixelBytes];
        _ = DdsImages.Decode(file, 1, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(OpaqueBlueGreenRed)).IsTrue();
    }

    /// <summary>Reads a tightly packed lower level when the payload length proves it.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_TightLowerLevel_ReadsFromTheTightOffset(CancellationToken token)
    {
        const string Top = "000000000000000000000000000000000000";
        var file = DdsTestFiles.Packed(new(0x03, 0x02), 0x09, 0x02, BlueGreenRed24Format, $"{Top}0A0B0C");
        var output = new byte[ImageSize.PixelBytes];
        _ = DdsImages.Decode(file, 1, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(OpaqueBlueGreenRed)).IsTrue();
    }

    /// <summary>Chooses between tight and aligned rows for payload lengths that do not prove either layout.</summary>
    /// <param name="pitch">The declared top row pitch.</param>
    /// <param name="bytes">The payload length.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x09U, 0x1E)]
    [Arguments(0x0AU, 0x1E)]
    [Arguments(0x0CU, 0x1B)]
    [Arguments(0x0CU, 0x1D)]
    public async Task Decode_AmbiguousPayloadLength_ReadsTheTopLevel(uint pitch, int bytes, CancellationToken token)
    {
        var file = DdsTestFiles.Packed(new(0x03, 0x02), pitch, 0x02, BlueGreenRed24Format, new('0', bytes * 0x02));
        var output = new byte[ImageSize.PixelBytes * 0x06];
        await Assert.That(DdsImages.Decode(file, output, token)).IsEqualTo(new(0x03, 0x02));
    }

    /// <summary>Accepts each supported packed pixel width.</summary>
    /// <param name="bits">The pixel bit count.</param>
    /// <param name="flags">The pixel format flags.</param>
    /// <param name="red">The red or luminance mask.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0x08U, LuminanceFlag, 0xFFU)]
    [Arguments(0x20U, ColorFlag, 0xFFU)]
    public async Task ReadMasks_SupportedWidths_AreAccepted(uint bits, uint flags, uint red)
    {
        var masks = DdsPixelFormat.ReadMasks(Format(bits, red, red << 0x08, red << 0x10, 0), flags);
        await Assert.That(masks.Bytes).IsEqualTo((int)(bits / 0x08));
    }

    /// <summary>Builds a DDS_PIXELFORMAT with the given bit count and masks.</summary>
    /// <param name="bits">The bit count.</param>
    /// <param name="red">The red mask.</param>
    /// <param name="green">The green mask.</param>
    /// <param name="blue">The blue mask.</param>
    /// <param name="alpha">The alpha mask.</param>
    /// <returns>The 32 format bytes.</returns>
    private static byte[] Format(uint bits, uint red, uint green, uint blue, uint alpha)
    {
        var format = new byte[DdsPixelFormat.ByteCount];
        BinaryPrimitives.WriteUInt32LittleEndian(format, DdsPixelFormat.ByteCount);
        BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(DdsPixelFormat.BitsField * sizeof(uint)), bits);
        BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(DdsPixelFormat.RedField * sizeof(uint)), red);
        BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(DdsPixelFormat.GreenField * sizeof(uint)), green);
        BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(DdsPixelFormat.BlueField * sizeof(uint)), blue);
        BinaryPrimitives.WriteUInt32LittleEndian(format.AsSpan(DdsPixelFormat.AlphaField * sizeof(uint)), alpha);
        return format;
    }
}
