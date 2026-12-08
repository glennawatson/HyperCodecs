// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks DDS texture and block layout against independently constructed wire examples.</summary>
public sealed class DdsImagesTests
{
    /// <summary>A legacy 24-bit BGR DDS_PIXELFORMAT.</summary>
    private const string BlueGreenRed24 = "200000004000000000000000180000000000FF0000FF0000FF00000000000000";

    /// <summary>A legacy 16-bit RGB565 DDS_PIXELFORMAT.</summary>
    private const string RedGreenBlue565 = "2000000040000000000000001000000000F80000E00700001F00000000000000";

    /// <summary>The full block dimension for BC1 through BC5.</summary>
    private const int Edge = 4;

    /// <summary>The number of bytes in the four pixels of a decoded block's first row.</summary>
    private const int BlockRowBytes = Edge * ImageSize.PixelBytes;

    /// <summary>Checks DXGI UNORM layouts with omitted, packed and sixteen-bit components.</summary>
    /// <param name="identifier">The DXGI format value.</param>
    /// <param name="payload">One packed source texel in hexadecimal.</param>
    /// <param name="expected">The decoded straight RGBA8 bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that checks the decoded texel.</returns>
    [Test]
    [Arguments(0x0BU, "FFFF010100008080", "FF010080")]
    [Arguments(0x18U, "FF030880", "FF8000AA")]
    [Arguments(0x23U, "FFFF8080", "FF8000FF")]
    [Arguments(0x31U, "1122", "112200FF")]
    [Arguments(0x38U, "8080", "800000FF")]
    [Arguments(0x3DU, "23", "230000FF")]
    [Arguments(0x41U, "3F", "0000003F")]
    [Arguments(0x55U, "00F8", "FF0000FF")]
    [Arguments(0x56U, "FFFF", "FFFFFFFF")]
    [Arguments(0x58U, "11223344", "332211FF")]
    [Arguments(0x73U, "A2F9", "99AA22FF")]
    public async Task Decode_DxgiUnorm_ExpandsPackedTexels(uint identifier, string payload, string expected, CancellationToken cancellationToken)
    {
        var file = DdsTestFiles.FourCharacterCode(new(1, 1), "DX10"u8, payload, identifier, 1);
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(DdsImages.Decode(file, output, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
    }

    /// <summary>Reads arbitrary historical masks and DWORD-aligned mip rows.</summary>
    /// <param name="cancellationToken">Cancels image reading.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    public async Task Decode_LegacyMasksAndPaddedMipmaps_ChecksLayout(CancellationToken cancellationToken)
    {
        ImageSize size = new(0x2, 0x2);
        var file = DdsTestFiles.Packed(size, 0x8, 0x2, BlueGreenRed24, "0000FF00FF00AABBFF0000112233CCDD665544EE");
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var decodedSize = DdsImages.Decode(file, pixels, cancellationToken);
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo("FF0000FF00FF00FF0000FFFF332211FF");
        await Assert.That(DdsImages.GetMipmapLevelCount(file, cancellationToken)).IsEqualTo(0x2);
        await Assert.That(DdsImages.GetSize(file, 1, cancellationToken)).IsEqualTo(new(1, 1));

        _ = DdsImages.Decode(file, 1, pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels.AsSpan(0, ImageSize.PixelBytes))).IsEqualTo("445566FF");
        await Assert.That(Convert.ToHexString(pixels.AsSpan(ImageSize.PixelBytes))).IsEqualTo("00FF00FF0000FFFF332211FF");
        var masked = DdsTestFiles.Packed(new(1, 1), sizeof(ushort), 1, RedGreenBlue565, "E007");
        _ = DdsImages.Decode(masked, pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels.AsSpan(0, ImageSize.PixelBytes))).IsEqualTo("00FF00FF");
    }

    /// <summary>Uses documented endpoint interpolation, bit order and alpha conventions.</summary>
    /// <param name="fourCharacterCode">The file's four-character format code.</param>
    /// <param name="block">The exact block in hexadecimal.</param>
    /// <param name="expected">The decoded first row in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels image reading.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    [Test]
    [Arguments("DXT1", "00F8E007E4000000", "FF0000FF00FF00FFAA5500FF55AA00FF")]
    [Arguments("DXT1", "E00700F8E4000000", "00FF00FFFF0000FF7F7F00FF00000000")]
    [Arguments("DXT3", "10FA00000000000000F8E00700000000", "FF000000FF000011FF0000AAFF0000FF")]
    [Arguments("DXT5", "FF0088060000000000F8E00700000000", "FF0000FFFF000000FF0000DAFF0000B6")]
    [Arguments("BC4S", "817F080000000000", "000000FFFF0000FF000000FF000000FF")]
    [Arguments("ATI2", "FFFF0000000000008080000000000000", "FF8000FFFF8000FFFF8000FFFF8000FF")]
    public async Task Decode_Blocks_UsesSpecifiedPlanes(string fourCharacterCode, string block, string expected, CancellationToken cancellationToken)
    {
        ImageSize size = new(Edge, Edge);
        var code = System.Text.Encoding.ASCII.GetBytes(fourCharacterCode);
        var file = DdsTestFiles.FourCharacterCode(size, code, block, 0, 0);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        _ = DdsImages.Decode(file, pixels, cancellationToken);

        await Assert.That(Convert.ToHexString(pixels.AsSpan(0, BlockRowBytes))).IsEqualTo(expected);
    }

    /// <summary>Checks DX10 premultiplied, opaque and straight alpha.</summary>
    /// <param name="alphaMode">The DX10 alpha-mode identifier.</param>
    /// <param name="expected">The decoded pixel as hexadecimal RGBA.</param>
    /// <param name="cancellationToken">Cancels image reading.</param>
    /// <returns>A task representing the asynchronous assertion.</returns>
    [Test]
    [Arguments(0x1U, "40302080")]
    [Arguments(0x2U, "80604080")]
    [Arguments(0x3U, "403020FF")]
    public async Task Decode_Dx10Alpha_ProducesStraightRedGreenBlueAlpha(uint alphaMode, string expected, CancellationToken cancellationToken)
    {
        var file = DdsTestFiles.FourCharacterCode(new(1, 1), "DX10"u8, "40302080", 0x1C, alphaMode);
        var pixels = new byte[ImageSize.PixelBytes];
        _ = DdsImages.Decode(file, pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo(expected);
    }

    /// <summary>Checks legacy and DX10 encoder payload order without using the decoder.</summary>
    /// <param name="encoding">The writer profile.</param>
    /// <param name="payloadOffset">The expected offset of pixels.</param>
    /// <param name="expected">The expected pixel bytes in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels image writing.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    [Test]
    [Arguments(DdsEncoding.RedGreenBlueAlpha32, DdsTestFiles.LegacyPayloadOffset, "11223344")]
    [Arguments(DdsEncoding.BlueGreenRedAlpha32, DdsTestFiles.LegacyPayloadOffset, "33221144")]
    [Arguments(DdsEncoding.RedGreenBlueAlpha32Dx10, DdsTestFiles.ExtendedPayloadOffset, "11223344")]
    public async Task Encode_Uncompressed_WritesExpectedBytes(DdsEncoding encoding, int payloadOffset, string expected, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        DdsImages.Encode(Convert.FromHexString("11223344"), new(1, 1), encoding, writer, cancellationToken);
        await Assert.That(writer.WrittenSpan.StartsWith("DDS "u8)).IsTrue();
        await Assert.That(Convert.ToHexString(writer.WrittenSpan[payloadOffset..])).IsEqualTo(expected);
    }
}
