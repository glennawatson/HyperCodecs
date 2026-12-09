// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.IffIlbm;

/// <summary>Transposes packed RGBA into word-padded ILBM planes.</summary>
internal static class IlbmEncodeRows
{
    /// <summary>The first alpha value represented by a set mask bit.</summary>
    private const byte OpaqueThreshold = 0x80;

    /// <summary>The pixel byte offset of alpha.</summary>
    private const int AlphaOffset = ImageSize.PixelBytes - 1;

    /// <summary>The highest bit position within a byte.</summary>
    private const int HighBit = IlbmHeader.BitsPerByte - 1;

    /// <summary>The RGBA bytes that produce one byte per plane.</summary>
    private const int BlockBytes = ImageSize.PixelBytes * IlbmHeader.BitsPerByte;

    /// <summary>One bit for each alpha sample in a sixteen-byte RGBA span.</summary>
    private const uint AlphaLanes = 0x8888;

    /// <summary>Places the first four red and green samples in the most significant half of their plane bytes.</summary>
    private static readonly Vector128<byte> FirstRedGreen = Vector128.Create(
        (byte)0xFF,
        0xFF,
        0xFF,
        0xFF,
        0x0C,
        0x08,
        0x04,
        0x00,
        0xFF,
        0xFF,
        0xFF,
        0xFF,
        0x0D,
        0x09,
        0x05,
        0x01);

    /// <summary>Places the last four red and green samples in the least significant half of their plane bytes.</summary>
    private static readonly Vector128<byte> LastRedGreen = Vector128.Create(
        (byte)0x0C,
        0x08,
        0x04,
        0x00,
        0xFF,
        0xFF,
        0xFF,
        0xFF,
        0x0D,
        0x09,
        0x05,
        0x01,
        0xFF,
        0xFF,
        0xFF,
        0xFF);

    /// <summary>Places the first four blue and alpha samples in the most significant half of their plane bytes.</summary>
    private static readonly Vector128<byte> FirstBlueAlpha = Vector128.Create(
        (byte)0xFF,
        0xFF,
        0xFF,
        0xFF,
        0x0E,
        0x0A,
        0x06,
        0x02,
        0xFF,
        0xFF,
        0xFF,
        0xFF,
        0x0F,
        0x0B,
        0x07,
        0x03);

    /// <summary>Places the last four blue and alpha samples in the least significant half of their plane bytes.</summary>
    private static readonly Vector128<byte> LastBlueAlpha = Vector128.Create(
        (byte)0x0E,
        0x0A,
        0x06,
        0x02,
        0xFF,
        0xFF,
        0xFF,
        0xFF,
        0x0F,
        0x0B,
        0x07,
        0x03,
        0xFF,
        0xFF,
        0xFF,
        0xFF);

    /// <summary>Gets whether the byte shuffle and bit extraction use the runtime's vector path.</summary>
    internal static bool CanVectorize => Vector128.IsHardwareAccelerated;

    /// <summary>Determines whether quantizing alpha requires a mask plane.</summary>
    /// <param name="pixels">The packed input image.</param>
    /// <param name="cancellationToken">Cancels scanning the input.</param>
    /// <returns>Whether any alpha sample falls below the opacity threshold.</returns>
    internal static bool HasTransparency(ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        if (CanVectorize)
        {
            while (pixels.Length >= Vector128<byte>.Count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if ((Vector128.Create(pixels).ExtractMostSignificantBits() & AlphaLanes) != AlphaLanes)
                {
                    return true;
                }

                pixels = pixels[Vector128<byte>.Count..];
            }
        }

        for (var index = AlphaOffset; index < pixels.Length; index += ImageSize.PixelBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (pixels[index] < OpaqueThreshold)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Stores one row as red, green, blue, then optional mask planes.</summary>
    /// <param name="pixels">The exact input pixels in this row.</param>
    /// <param name="planes">The interleaved plane rows, including their word alignment.</param>
    /// <param name="header">The chosen plane layout.</param>
    /// <param name="vectorize">Whether to use the byte transpose kernel.</param>
    /// <param name="cancellationToken">Cancels writing a wide row.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, Span<byte> planes, IlbmHeader header, bool vectorize, CancellationToken cancellationToken)
    {
        planes.Clear();
        var planeBytes = header.PlaneBytes;
        var mask = header.Mask == IlbmMask.Plane;
        var column = 0;
        if (vectorize)
        {
            while (pixels.Length >= BlockBytes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteBlock(pixels, planes[column..], planeBytes, mask);
                pixels = pixels[BlockBytes..];
                column++;
            }
        }

        WriteScalar(pixels, planes[column..], planeBytes, mask, cancellationToken);
    }

    /// <summary>Gathers the eight most significant bits of each selected component into a plane byte.</summary>
    /// <param name="pixels">At least eight packed input pixels.</param>
    /// <param name="planes">The plane rows sliced to the column of the output byte.</param>
    /// <param name="planeBytes">The stride in bytes between planes.</param>
    /// <param name="mask">Whether to write the one-bit mask.</param>
    private static void WriteBlock(ReadOnlySpan<byte> pixels, Span<byte> planes, int planeBytes, bool mask)
    {
        var first = Vector128.Create(pixels);
        var last = Vector128.Create(pixels[Vector128<byte>.Count..]);
        var redGreen = Vector128.Shuffle(first, FirstRedGreen) | Vector128.Shuffle(last, LastRedGreen);
        var blueAlpha = Vector128.Shuffle(first, FirstBlueAlpha) | Vector128.Shuffle(last, LastBlueAlpha);
        var greenStart = IlbmHeader.BitsPerByte * planeBytes;
        var blueStart = greenStart + greenStart;
        for (var bit = 0; bit < IlbmHeader.BitsPerByte; bit++)
        {
            // A 32-bit shift may mix the low bits of adjacent bytes, but only the top bit of each byte is extracted.
            var shift = HighBit - bit;
            var redGreenBits = Vector128.ShiftLeft(redGreen.AsUInt32(), shift).AsByte().ExtractMostSignificantBits();
            var blueAlphaBits = Vector128.ShiftLeft(blueAlpha.AsUInt32(), shift).AsByte().ExtractMostSignificantBits();
            var offset = bit * planeBytes;
            planes[offset] = (byte)redGreenBits;
            planes[greenStart + offset] = (byte)(redGreenBits >> IlbmHeader.BitsPerByte);
            planes[blueStart + offset] = (byte)blueAlphaBits;
        }

        if (!mask)
        {
            return;
        }

        planes[IlbmEncoder.ColorPlanes * planeBytes] = (byte)(blueAlpha.ExtractMostSignificantBits() >> IlbmHeader.BitsPerByte);
    }

    /// <summary>Writes individual pixels when the input is too short for the transpose kernel.</summary>
    /// <param name="pixels">The remaining packed input pixels.</param>
    /// <param name="planes">The plane rows sliced to the first writable byte.</param>
    /// <param name="planeBytes">The stride in bytes between planes.</param>
    /// <param name="mask">Whether to write the one-bit mask.</param>
    /// <param name="cancellationToken">Cancels writing a wide row.</param>
    private static void WriteScalar(ReadOnlySpan<byte> pixels, Span<byte> planes, int planeBytes, bool mask, CancellationToken cancellationToken)
    {
        var pixelCount = pixels.Length / ImageSize.PixelBytes;
        for (var x = 0; x < pixelCount; x++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pixel = pixels[(x * ImageSize.PixelBytes)..];
            var bit = 1 << (HighBit - (x % IlbmHeader.BitsPerByte));
            var column = x / IlbmHeader.BitsPerByte;
            WritePixel(pixel, planes[column..], planeBytes, bit);
            if (mask && pixel[AlphaOffset] >= OpaqueThreshold)
            {
                planes[(IlbmEncoder.ColorPlanes * planeBytes) + column] |= (byte)bit;
            }
        }
    }

    /// <summary>Writes one pixel to its eight planes per color component.</summary>
    /// <param name="pixel">The selected RGBA pixel.</param>
    /// <param name="planes">The plane rows sliced to the writable byte.</param>
    /// <param name="planeBytes">The stride in bytes between planes.</param>
    /// <param name="destinationBit">The mask selecting the pixel's bit in the plane byte.</param>
    private static void WritePixel(ReadOnlySpan<byte> pixel, Span<byte> planes, int planeBytes, int destinationBit)
    {
        for (var component = 0; component < AlphaOffset; component++)
        {
            var offset = component * IlbmHeader.BitsPerByte * planeBytes;
            var sample = pixel[component];
            for (var bit = 0; bit < IlbmHeader.BitsPerByte; bit++)
            {
                planes[offset] |= (byte)(((sample >> bit) & 1) * destinationBit);
                offset += planeBytes;
            }
        }
    }
}
