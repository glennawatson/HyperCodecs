// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Pcx;

namespace HyperCodecs.Tests;

/// <summary>Checks how PCX header palettes are chosen for bilevel and four-colour images.</summary>
public sealed class PcxPaletteTests
{
    /// <summary>The offset of the header palette.</summary>
    private const int PaletteOffset = 16;

    /// <summary>The offset of the bit depth.</summary>
    private const int DepthOffset = 3;

    /// <summary>The offset of the right edge.</summary>
    private const int RightOffset = 8;

    /// <summary>The offset of the plane count.</summary>
    private const int PlanesOffset = 65;

    /// <summary>The offset of the stride.</summary>
    private const int StrideOffset = 66;

    /// <summary>The version that stores a custom EGA palette.</summary>
    private const byte CustomVersion = 2;

    /// <summary>The width of the bilevel test rows.</summary>
    private const int BilevelWidth = 2;

    /// <summary>The bits per index of the four-colour test rows.</summary>
    private const byte FourColorDepth = 2;

    /// <summary>The bytes in one palette entry.</summary>
    private const int ColorBytes = 3;

    /// <summary>The width of the four-colour test rows.</summary>
    private const int Width = 4;

    /// <summary>Uses the stored colours of a bilevel image with a custom palette.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BilevelCustomPalette_UsesStoredColors(CancellationToken cancellationToken)
    {
        var source = Create(CustomVersion, 1, BilevelWidth, [0x80, 0x00]);
        byte[] palette = [10, 20, 30, 40, 50, 60];
        palette.CopyTo(source, PaletteOffset);
        var pixels = new byte[BilevelWidth * ImageSize.PixelBytes];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        byte[] expected = [40, 50, 60, 0xFF, 10, 20, 30, 0xFF];
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Uses black and white when the version cannot store a palette or the stored palette is empty.</summary>
    /// <param name="version">The format version.</param>
    /// <param name="hasPalette">Whether the header holds palette bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)3, true)]
    [Arguments(CustomVersion, false)]
    public async Task Decode_BilevelWithoutUsablePalette_UsesBlackAndWhite(byte version, bool hasPalette, CancellationToken cancellationToken)
    {
        var source = Create(version, 1, BilevelWidth, [0x80, 0x00]);
        byte[] palette = [10, 20, 30, 40, 50, 60];
        if (hasPalette)
        {
            palette.CopyTo(source, PaletteOffset);
        }

        var pixels = new byte[BilevelWidth * ImageSize.PixelBytes];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        byte[] expected = [0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0xFF];
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Treats four-colour header bytes as a colour table when any field other than the CGA selectors is set.</summary>
    /// <param name="offset">The palette byte that makes the table a real colour table.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    public async Task Decode_FourColorPaletteWithColorBytes_UsesStoredColors(int offset, CancellationToken cancellationToken)
    {
        var source = Create(CustomVersion, FourColorDepth, Width, [0x1B, 0x00]);
        source[PaletteOffset + offset] = 0x01;
        var pixels = new byte[Width * ImageSize.PixelBytes];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        for (var index = 0; index < Width; index++)
        {
            var entry = source.AsSpan(PaletteOffset + (index * ColorBytes), ColorBytes);
            await Assert.That(pixels.AsSpan(index * ImageSize.PixelBytes, ColorBytes).SequenceEqual(entry)).IsTrue();
            await Assert.That(pixels[(index * ImageSize.PixelBytes) + ColorBytes]).IsEqualTo(byte.MaxValue);
        }
    }

    /// <summary>Resolves the CGA palette selectors without the bright flag.</summary>
    /// <param name="flags">The foreground byte with the palette and monochrome selectors.</param>
    /// <param name="expected">The expected four pixels in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0x00, "0000AAFF" + "00AA00FF" + "AA0000FF" + "AA5500FF")]
    [Arguments((byte)0x80, "0000AAFF" + "00AAAAFF" + "AA0000FF" + "AAAAAAFF")]
    public async Task Decode_CgaSelectors_ResolvesHardwareColors(byte flags, string expected, CancellationToken cancellationToken)
    {
        const int BackgroundOffset = PaletteOffset;
        const int ForegroundOffset = PaletteOffset + ColorBytes;
        const byte BlueBackground = 0x10;
        var source = Create(CustomVersion, FourColorDepth, Width, [0x1B, 0x00]);
        source[BackgroundOffset] = BlueBackground;
        source[ForegroundOffset] = flags;
        var pixels = new byte[Width * ImageSize.PixelBytes];
        _ = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(Convert.ToHexString(pixels)).IsEqualTo(expected);
    }

    /// <summary>Builds a one-row uncompressed PCX image.</summary>
    /// <param name="version">The format version.</param>
    /// <param name="bits">The bits per plane.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="data">The stored row.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] Create(byte version, byte bits, int width, ReadOnlySpan<byte> data)
    {
        var source = new byte[PcxHeader.Length + data.Length];
        source[0] = 0x0A;
        source[1] = version;
        source[DepthOffset] = bits;
        source[PlanesOffset] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(RightOffset), (ushort)(width - 1));
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(StrideOffset), (ushort)data.Length);
        data.CopyTo(source.AsSpan(PcxHeader.Length));
        return source;
    }
}
