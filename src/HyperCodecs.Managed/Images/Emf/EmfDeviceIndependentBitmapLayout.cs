// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Emf;

/// <summary>The checked layout of an uncompressed embedded device-independent bitmap.</summary>
/// <param name="Width">The full bitmap width.</param>
/// <param name="Height">The full bitmap height.</param>
/// <param name="Stride">The padded row length.</param>
/// <param name="PixelBytes">The encoded bytes per pixel.</param>
/// <param name="TopDown">Whether the encoded rows begin at the top.</param>
internal readonly record struct EmfDeviceIndependentBitmapLayout(int Width, int Height, int Stride, int PixelBytes, bool TopDown)
{
    /// <summary>The minimum supported bitmap information header size.</summary>
    private const int HeaderBytes = 40;

    /// <summary>The offset of the bitmap height.</summary>
    private const int HeightOffset = 8;

    /// <summary>The offset of the bitmap plane count.</summary>
    private const int PlanesOffset = 12;

    /// <summary>The offset of the bits per pixel.</summary>
    private const int BitsOffset = 14;

    /// <summary>The offset of the compression mode.</summary>
    private const int CompressionOffset = 16;

    /// <summary>The number of bits in an encoded byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits in a packed BGR pixel.</summary>
    private const int BlueGreenRedBits = 24;

    /// <summary>The bits in a packed BGRX pixel.</summary>
    private const int BlueGreenRedUnusedBits = 32;

    /// <summary>The row alignment of a color device independent bitmap.</summary>
    private const int DoubleWord = sizeof(uint);

    /// <summary>Checks the dimensions, encoding and stride against the available pixels.</summary>
    /// <param name="header">The declared bitmap header payload.</param>
    /// <param name="bitsLength">The actual length of the declared pixel payload.</param>
    /// <returns>The checked layout.</returns>
    /// <exception cref="InvalidDataException">The bitmap fields, dimensions, or pixel payload are invalid.</exception>
    /// <exception cref="NotSupportedException">The bitmap information header or compression is not supported.</exception>
    internal static EmfDeviceIndependentBitmapLayout Read(ReadOnlySpan<byte> header, int bitsLength)
    {
        var length = EmfRecord.UInt32(header, 0);
        if (length > header.Length)
        {
            throw new InvalidDataException("Truncated enhanced metafile DIB header.");
        }

        if (length < HeaderBytes || EmfRecord.UInt32(header, CompressionOffset) != 0)
        {
            throw new NotSupportedException("The enhanced metafile DIB header or compression is not supported.");
        }

        var width = EmfRecord.Int32(header, sizeof(uint));
        var rawHeight = EmfRecord.Int32(header, HeightOffset);
        if (width <= 0 || rawHeight is 0 or int.MinValue || EmfRecord.UInt16(header, PlanesOffset) != 1)
        {
            throw new InvalidDataException("Invalid enhanced metafile DIB dimensions or planes.");
        }

        var height = Math.Abs(rawHeight);
        var pixelBytes = BytesPerPixel(header);
        var stride = (((long)width * pixelBytes) + DoubleWord - 1) & -DoubleWord;
        if (stride > bitsLength || height > bitsLength / stride)
        {
            throw new InvalidDataException("Truncated enhanced metafile DIB pixels.");
        }

        return new(width, height, (int)stride, pixelBytes, rawHeight < 0);
    }

    /// <summary>Gets an encoded row in top-down image order.</summary>
    /// <param name="bits">The checked bitmap pixel payload.</param>
    /// <param name="row">The top-down row coordinate.</param>
    /// <returns>The row including padding.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> Row(ReadOnlySpan<byte> bits, int row) =>
        bits.Slice((TopDown ? row : Height - row - 1) * Stride, Stride);

    /// <summary>Reads the supported BGR or BGRX byte count.</summary>
    /// <param name="header">The checked bitmap information header.</param>
    /// <returns>The number of bytes per encoded pixel.</returns>
    /// <exception cref="NotSupportedException">The storage uses a bit depth other than 24 or 32.</exception>
    private static int BytesPerPixel(ReadOnlySpan<byte> header)
    {
        var bits = EmfRecord.UInt16(header, BitsOffset);
        return bits is BlueGreenRedBits or BlueGreenRedUnusedBits
            ? bits / ByteBits
            : throw new NotSupportedException("Only uncompressed 24- and 32-bit enhanced metafile DIBs are supported.");
    }
}
