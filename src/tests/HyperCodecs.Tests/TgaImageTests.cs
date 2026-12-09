// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the TGA raster against reference images and format boundary cases.</summary>
public sealed class TgaImageTests
{
    /// <summary>The width of the independently encoded samples.</summary>
    private const int FixtureWidth = 128;

    /// <summary>The height of the independently encoded samples.</summary>
    private const int FixtureHeight = 96;

    /// <summary>The number of bytes in the TGA 2.0 extension.</summary>
    private const int ExtensionLength = 495;

    /// <summary>The number of bytes in the TGA 2.0 footer.</summary>
    private const int FooterLength = 26;

    /// <summary>The offset of the extension's attribute type.</summary>
    private const int AttributeTypeOffset = ExtensionLength - 1;

    /// <summary>The start of the signature in the footer.</summary>
    private const int SignatureOffset = 8;

    /// <summary>The offset of the dimension words in a TGA header.</summary>
    private const int DimensionsOffset = 12;

    /// <summary>The offset of the image type in a TGA header.</summary>
    private const int ImageTypeOffset = 2;

    /// <summary>Compares all supported image types with FFmpeg's RGBA output.</summary>
    /// <param name="name">The image type and compression used by the independent encoder.</param>
    /// <param name="cancellationToken">Cancels fixture reads and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("color-raw")]
    [Arguments("color-rle")]
    [Arguments("gray-raw")]
    [Arguments("gray-rle")]
    [Arguments("indexed-raw")]
    [Arguments("indexed-rle")]
    public async Task Decode_ReferenceImage_MatchesRedGreenBlueAlpha(string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", $"image-tga-{name}.tga");
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(source, output, cancellationToken);
        await Assert.That(size).IsEqualTo(new(FixtureWidth, FixtureHeight));
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Normalizes scan order, reads packed channels and preserves palette offsets.</summary>
    /// <param name="file">The complete signatureless image, in hexadecimal.</param>
    /// <param name="expected">The expected top-down RGBA pixels, in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("000002000000000001000100020002001810FFFFFF0000FF00FF00FF0000", "0000FFFF00FF00FFFF0000FFFFFFFFFF")]
    [Arguments("00000B00000000000000000002000200083003808040FF", "808080FF808080FFFFFFFFFF404040FF")]
    [Arguments("00000300000000000000000001000400086010203040", "101010FF303030FF202020FF404040FF")]
    [Arguments("0000030000000000000000000100050008A01050203040", "101010FF202020FF303030FF404040FF505050FF")]
    [Arguments("020101010102001800000000020001001020BEEF0000FF00FF0001010201", "FF0000FF00FF00FF")]
    [Arguments("00000200000000000000000002000100102100FC1F00", "FF0000FF0000FF00")]
    [Arguments("000002000000000000000000020001000F2000FC1F00", "FF0000FF0000FFFF")]
    [Arguments("000003000000000000000000020001001028204080FF", "20202040808080FF")]
    [Arguments("000002000000000000000000050001002028030201040D0C0B0E1716151821201F222B2A292C", "010203040B0C0D0E151617181F202122292A2B2C")]
    [Arguments("000002000000000000000000050001002020030201040D0C0B0E1716151821201F222B2A292C", "010203FF0B0C0DFF151617FF1F2021FF292A2BFF")]
    public async Task Decode_SignaturelessLayout_NormalizesPixels(string file, string expected, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(file);
        var output = new byte[ImageDecoders.GetSize(source, cancellationToken).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
    }

    /// <summary>Reads the extension's alpha interpretation in preference to the header.</summary>
    /// <param name="type">The attribute type stored in the extension.</param>
    /// <param name="expected">The expected straight-alpha RGBA pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, "401020FF002030FF")]
    [Arguments(1, "401020FF002030FF")]
    [Arguments(2, "4010208000203000")]
    [Arguments(3, "4010208000203000")]
    [Arguments(4, "8020408000000000")]
    [Arguments(5, "401020FF002030FF")]
    public async Task Decode_ExtensionAttributeType_UsesDeclaredAlpha(int type, string expected, CancellationToken cancellationToken)
    {
        var image = Convert.FromHexString("0000020000000000000000000200010020282010408030200000");
        var source = WithFooter(image, (byte)type);
        var output = new byte[ImageDecoders.GetSize(source, cancellationToken).RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, output, cancellationToken);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(expected);
    }

    /// <summary>Rejects an oversized packet, a truncated packet and an unavailable palette index.</summary>
    /// <param name="file">The malformed image, in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00000B00000000000000000002000100082082FF")]
    [Arguments("00000B0000000000000000000200010008200140")]
    [Arguments("00000B00000000000000000002000100082081")]
    [Arguments("000101010001001800000000010001000820FFFFFF00")]
    public async Task Decode_InvalidRaster_RejectsData(string file, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(file);
        var output = new byte[ImageDecoders.GetSize(source, cancellationToken).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a raster which would need to consume the extension as pixel data.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedRasterBeforeExtension_RejectsData(CancellationToken cancellationToken)
    {
        var source = WithFooter(Convert.FromHexString("000002000000000000000000020001001820FFFFFF"), 0);
        var output = new byte[ImageDecoders.GetSize(source, cancellationToken).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Mutates small signed files without changing their dimensions or growing the output.</summary>
    /// <param name="file">A supported image to mutate, in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels the bounded fuzz run.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("00000B00000000000000000002000100082081FF")]
    [Arguments("000101010001001800000000020001000820FFFFFF0101")]
    [Arguments("0000020000000000000000000200010020282010408030200000")]
    public async Task Decode_MutatedSignedFile_RejectsDataOrWritesOnlyRaster(string file, CancellationToken cancellationToken)
    {
        const int Iterations = 128;
        const int Seed = 0x544741;
        const int OpaqueExtension = 0;
        const byte Guard = 0xA5;
        var original = WithFooter(Convert.FromHexString(file), OpaqueExtension);
        var source = new byte[original.Length];
        var size = ImageDecoders.GetSize(original, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        var random = new SeededRandom(Seed);
        var accepted = 0;
        var rejected = 0;
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            original.AsSpan().CopyTo(source);
            if (iteration != 0)
            {
                var changed = iteration == 1 ? ImageTypeOffset : random.Next(source.Length - FooterLength + SignatureOffset);
                source[changed] = iteration == 1 ? (byte)0 : (byte)random.Next(byte.MaxValue + 1);
            }

            original.AsSpan(DimensionsOffset, sizeof(uint)).CopyTo(source.AsSpan(DimensionsOffset));
            output[^1] = Guard;
            var decoded = TryDecode(source, output, cancellationToken);
            if (decoded.HasValue)
            {
                await Assert.That(decoded.GetValueOrDefault()).IsEqualTo(size);
                accepted++;
            }
            else
            {
                rejected++;
            }

            await Assert.That(output[^1]).IsEqualTo(Guard);
        }

        await Assert.That(accepted).IsGreaterThan(0);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Decodes a mutated file and only accepts a well-formed raster of the original size.</summary>
    /// <param name="source">The mutated image.</param>
    /// <param name="output">The expected raster plus a guard byte.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions, or null for invalid image data.</returns>
    private static ImageSize? TryDecode(byte[] source, byte[] output, CancellationToken cancellationToken)
    {
        try
        {
            return ImageDecoders.Decode(source, output, cancellationToken);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Appends a TGA 2.0 footer pointing to an extension with just the required fields.</summary>
    /// <param name="image">The complete image before the extension.</param>
    /// <param name="type">The extension's alpha type.</param>
    /// <returns>The complete TGA file.</returns>
    private static byte[] WithFooter(ReadOnlySpan<byte> image, byte type)
    {
        var source = new byte[image.Length + ExtensionLength + FooterLength];
        image.CopyTo(source);
        var extension = source.AsSpan(image.Length, ExtensionLength);
        BinaryPrimitives.WriteUInt16LittleEndian(extension, ExtensionLength);
        extension[AttributeTypeOffset] = type;
        var footer = source.AsSpan(^FooterLength);
        BinaryPrimitives.WriteUInt32LittleEndian(footer, (uint)image.Length);
        "TRUEVISION-XFILE.\0"u8.CopyTo(footer[SignatureOffset..]);
        return source;
    }
}
