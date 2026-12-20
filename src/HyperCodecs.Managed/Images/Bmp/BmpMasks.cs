// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Bmp;

/// <summary>Extracts straight-alpha RGBA components from a packed bitmap sample.</summary>
/// <param name="Red">The red channel mask.</param>
/// <param name="Green">The green channel mask.</param>
/// <param name="Blue">The blue channel mask.</param>
/// <param name="Alpha">The optional alpha channel mask.</param>
internal readonly record struct BmpMasks(BmpChannel Red, BmpChannel Green, BmpChannel Blue, BmpChannel Alpha)
{
    /// <summary>The byte position of the green channel mask relative to the red mask.</summary>
    private const int GreenField = sizeof(uint);

    /// <summary>The byte position of the blue channel mask relative to the red mask.</summary>
    private const int BlueField = sizeof(ulong);

    /// <summary>The byte position of the alpha channel mask relative to the red mask.</summary>
    private const int AlphaField = 12;

    /// <summary>The byte length of four channel masks.</summary>
    private const int RedGreenBlueAlphaMaskLength = 16;

    /// <summary>The red sample bits in an uncompressed 16-bit RGB bitmap.</summary>
    private const uint RedGreenBlue555Red = 0x7C00;

    /// <summary>The green sample bits in an uncompressed 16-bit RGB bitmap.</summary>
    private const uint RedGreenBlue555Green = 0x03E0;

    /// <summary>The blue sample bits in an uncompressed 16-bit RGB bitmap.</summary>
    private const uint RedGreenBlue555Blue = 0x001F;

    /// <summary>Reads the default or explicit channel masks.</summary>
    /// <param name="source">The DIB starting at its header.</param>
    /// <param name="header">The validated bitmap header.</param>
    /// <param name="paletteOffset">Receives the offset after the header and any external masks.</param>
    /// <returns>The pixel channel masks.</returns>
    internal static BmpMasks Read(ReadOnlySpan<byte> source, BmpHeader header, out int paletteOffset)
    {
        paletteOffset = header.HeaderLength;
        if (header.Compression is not (BmpCompression.BitFields or BmpCompression.AlphaBitFields))
        {
            return new(BmpChannel.Create(RedGreenBlue555Red), BmpChannel.Create(RedGreenBlue555Green), BmpChannel.Create(RedGreenBlue555Blue), default);
        }

        var explicitAlpha = header.Compression == BmpCompression.AlphaBitFields;
        var masks = ReadFields(source, header.HeaderLength, explicitAlpha, ref paletteOffset);
        return ReadMasks(masks, explicitAlpha, header.BitsPerPixel);
    }

    /// <summary>Validates masks for the specified storage depth.</summary>
    /// <param name="masks">The requested channel masks.</param>
    /// <param name="explicitAlpha">Whether an alpha mask is required.</param>
    /// <param name="depth">The stored pixel bit depth.</param>
    /// <returns>The validated channels.</returns>
    /// <exception cref="InvalidDataException">The masks do not define a valid bitmap sample.</exception>
    internal static BmpMasks Validate(BmpChannelMasks masks, bool explicitAlpha, int depth)
    {
        if (masks.Red == 0 || masks.Green == 0 || masks.Blue == 0 || (explicitAlpha && masks.Alpha == 0))
        {
            throw new InvalidDataException("A required BMP channel mask is empty.");
        }

        ValidateNonOverlapping(masks.Red, masks.Green, masks.Blue, masks.Alpha, depth);
        return new(BmpChannel.Create(masks.Red), BmpChannel.Create(masks.Green), BmpChannel.Create(masks.Blue), BmpChannel.Create(masks.Alpha));
    }

    /// <summary>Returns the RGBA8 bytes as a little-endian word.</summary>
    /// <param name="sample">The packed pixel sample.</param>
    /// <returns>The red, green, blue and alpha bytes.</returns>
    internal uint Convert(uint sample)
    {
        var alpha = Alpha.Maximum == 0 ? byte.MaxValue : Alpha.Extract(sample);
        return BmpPalette.Pack(Red.Extract(sample), Green.Extract(sample), Blue.Extract(sample), alpha);
    }

    /// <summary>Finds the channels stored inside or immediately after the header.</summary>
    /// <param name="source">The DIB starting at its header.</param>
    /// <param name="headerLength">The bitmap information header length.</param>
    /// <param name="explicitAlpha">Whether an alpha mask is required.</param>
    /// <param name="paletteOffset">Receives the offset after any external masks.</param>
    /// <returns>The bytes holding the channel masks.</returns>
    /// <exception cref="InvalidDataException">The channel masks are truncated.</exception>
    private static ReadOnlySpan<byte> ReadFields(ReadOnlySpan<byte> source, int headerLength, bool explicitAlpha, scoped ref int paletteOffset)
    {
        var count = explicitAlpha || headerLength >= BmpHeader.V3Length ? RedGreenBlueAlphaMaskLength : AlphaField;
        var maskEnd = BmpHeader.InformationLength + count;
        if (maskEnd > source.Length || (headerLength != BmpHeader.InformationLength && maskEnd > headerLength))
        {
            throw new InvalidDataException("The BMP channel masks are truncated.");
        }

        paletteOffset = Math.Max(paletteOffset, maskEnd);
        return source[BmpHeader.InformationLength..maskEnd];
    }

    /// <summary>Checks that the channels have distinct, representable, contiguous masks.</summary>
    /// <param name="source">The bytes holding the channel masks.</param>
    /// <param name="explicitAlpha">Whether an alpha mask is required.</param>
    /// <param name="depth">The pixel bit depth.</param>
    /// <returns>The validated channel masks.</returns>
    /// <exception cref="InvalidDataException">A required channel mask is empty.</exception>
    private static BmpMasks ReadMasks(ReadOnlySpan<byte> source, bool explicitAlpha, int depth)
    {
        var red = BinaryPrimitives.ReadUInt32LittleEndian(source);
        var green = BinaryPrimitives.ReadUInt32LittleEndian(source[GreenField..]);
        var blue = BinaryPrimitives.ReadUInt32LittleEndian(source[BlueField..]);
        var alpha = source.Length == RedGreenBlueAlphaMaskLength ? BinaryPrimitives.ReadUInt32LittleEndian(source[AlphaField..]) : 0U;
        return Validate(new(red, green, blue, alpha), explicitAlpha, depth);
    }

    /// <summary>Rejects bits used by multiple channels or outside the sample.</summary>
    /// <param name="red">The red channel mask.</param>
    /// <param name="green">The green channel mask.</param>
    /// <param name="blue">The blue channel mask.</param>
    /// <param name="alpha">The alpha channel mask.</param>
    /// <param name="depth">The pixel bit depth.</param>
    /// <exception cref="InvalidDataException">The masks overlap or exceed the pixel depth.</exception>
    private static void ValidateNonOverlapping(uint red, uint green, uint blue, uint alpha, int depth)
    {
        var redGreenBlue = red | green | blue;
        var overlap = (red & green) | ((red | green) & blue) | (redGreenBlue & alpha);
        if (overlap != 0 || (depth == BmpHeader.WordDepth && (redGreenBlue | alpha) > ushort.MaxValue))
        {
            throw new InvalidDataException("The BMP channel masks overlap or exceed the pixel depth.");
        }
    }
}
