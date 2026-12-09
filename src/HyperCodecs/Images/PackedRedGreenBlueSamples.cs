// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images;

/// <summary>Compacts four-byte pixels to 24-bit RGB without changing the colour samples.</summary>
internal static class PackedRedGreenBlueSamples
{
    /// <summary>The bytes in an output pixel.</summary>
    internal const int PixelBytes = ImageSize.PixelBytes - 1;

    /// <summary>The blue sample in RGB order and the red sample in BGR order.</summary>
    private const int Blue = PixelBytes - 1;

    /// <summary>The number of RGB bytes produced by shuffling four input pixels.</summary>
    private const int VectorRedGreenBlueBytes = ImageSize.PixelBytes * PixelBytes;

    /// <summary>Selects RGB bytes from four pixels in RGBA order.</summary>
    private static readonly Vector128<byte> RedGreenBlueIndices =
        Vector128.Create((byte)0x00, 0x01, 0x02, 0x04, 0x05, 0x06, 0x08, 0x09, 0x0A, 0x0C, 0x0D, 0x0E, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>Selects RGB bytes from four pixels in BGRA order.</summary>
    private static readonly Vector128<byte> BlueGreenRedIndices =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0x06, 0x05, 0x04, 0x0A, 0x09, 0x08, 0x0E, 0x0D, 0x0C, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>Copies the RGB samples while dropping the fourth byte in each pixel.</summary>
    /// <param name="source">The exact four-byte pixel input.</param>
    /// <param name="destination">The exact packed RGB output span.</param>
    /// <param name="blueGreenRed">Whether the input is in BGR instead of RGB order.</param>
    /// <param name="vectorize">Whether to use SIMD before the scalar tail.</param>
    internal static void Copy(ReadOnlySpan<byte> source, Span<byte> destination, bool blueGreenRed, bool vectorize)
    {
        if (vectorize)
        {
            var indices = blueGreenRed ? BlueGreenRedIndices : RedGreenBlueIndices;

            // Each store's last four bytes are overwritten by subsequent pixels.
            while (destination.Length >= Vector128<byte>.Count)
            {
                var block = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                Vector128.Shuffle(block, indices).StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[Vector128<byte>.Count..];
                destination = destination[VectorRedGreenBlueBytes..];
            }
        }

        var red = blueGreenRed ? Blue : 0;
        var blue = Blue - red;
        while (!destination.IsEmpty)
        {
            destination[0] = source[red];
            destination[1] = source[1];
            destination[Blue] = source[blue];
            source = source[ImageSize.PixelBytes..];
            destination = destination[PixelBytes..];
        }
    }

    /// <summary>Stores exactly four packed RGB pixels from a SIMD block with a padding byte after each pixel.</summary>
    /// <param name="redGreenBlueUnused">The four pixels in RGBX order.</param>
    /// <param name="destination">At least twelve bytes for the packed pixels.</param>
    internal static void WriteBlock(Vector128<byte> redGreenBlueUnused, Span<byte> destination)
    {
        const int LastWord = 2;
        var packed = Vector128.Shuffle(redGreenBlueUnused, RedGreenBlueIndices);
        var first = packed.GetLower();
        var last = packed.AsUInt32().GetElement(LastWord);
        MemoryMarshal.Write(destination, in first);
        MemoryMarshal.Write(destination[sizeof(ulong)..], in last);
    }

    /// <summary>Interleaves sixteen pixels from byte planes without writing a fourth byte per pixel.</summary>
    /// <param name="red">The sixteen red samples.</param>
    /// <param name="green">The sixteen green samples.</param>
    /// <param name="blue">The sixteen blue samples.</param>
    /// <param name="destination">At least 48 bytes for the packed pixels.</param>
    internal static void WritePlanarBlock(Vector128<byte> red, Vector128<byte> green, Vector128<byte> blue, Span<byte> destination)
    {
        WritePlanarHalf(VectorZip.LowerBytes(red, green), VectorZip.LowerBytes(blue, Vector128<byte>.Zero), destination);
        WritePlanarHalf(VectorZip.UpperBytes(red, green), VectorZip.UpperBytes(blue, Vector128<byte>.Zero), destination[(VectorRedGreenBlueBytes + VectorRedGreenBlueBytes)..]);
    }

    /// <summary>Packs eight pixels from paired colour samples.</summary>
    /// <param name="redGreen">The alternating red and green samples.</param>
    /// <param name="bluePadding">The blue samples separated by padding lanes.</param>
    /// <param name="destination">The destination for the packed pixels.</param>
    private static void WritePlanarHalf(Vector128<byte> redGreen, Vector128<byte> bluePadding, Span<byte> destination)
    {
        WriteBlock(VectorZip.LowerWords(redGreen, bluePadding), destination);
        WriteBlock(VectorZip.UpperWords(redGreen, bluePadding), destination[VectorRedGreenBlueBytes..]);
    }
}
