// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Netpbm;

/// <summary>Decodes PBM bitmaps, where a set bit represents black.</summary>
internal static class NetpbmBitmap
{
    /// <summary>The number of pixels stored in a packed byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>The four most significant bits, each repeated for its RGBA channels.</summary>
    private static readonly Vector128<byte> UpperBitMasks =
        Vector128.Create((byte)0x80, 0x80, 0x80, 0x80, 0x40, 0x40, 0x40, 0x40, 0x20, 0x20, 0x20, 0x20, 0x10, 0x10, 0x10, 0x10);

    /// <summary>The four least significant bits, each repeated for its RGBA channels.</summary>
    private static readonly Vector128<byte> LowerBitMasks =
        Vector128.Create((byte)0x08, 0x08, 0x08, 0x08, 0x04, 0x04, 0x04, 0x04, 0x02, 0x02, 0x02, 0x02, 0x01, 0x01, 0x01, 0x01);

    /// <summary>Decodes ASCII bits, which need not have separators between adjacent pixels.</summary>
    /// <param name="source">The plain raster.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The raster is truncated or contains a value other than zero or one.</exception>
    internal static void DecodePlain(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        while (!destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            NetpbmTokens.SkipSeparators(ref source, cancellationToken);
            if (source.IsEmpty || source[0] is not ((byte)'0' or (byte)'1'))
            {
                throw new InvalidDataException("The plain PBM raster ended or contains an invalid bit.");
            }

            WriteBit(destination, source[0] - (byte)'0');
            source = source[1..];
            destination = destination[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Decodes rows of MSB-first bits, discarding padding at the end of each row.</summary>
    /// <param name="source">The packed raster.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The raster is shorter than the declared dimensions require.</exception>
    internal static void DecodePacked(ReadOnlySpan<byte> source, Span<byte> destination, ImageSize size, CancellationToken cancellationToken)
    {
        var packedStride = (size.Width + BitsPerByte - 1) / BitsPerByte;
        if (source.Length / packedStride < size.Height)
        {
            throw new InvalidDataException("The packed PBM raster is truncated.");
        }

        var stride = size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DecodePackedRow(source[..packedStride], destination[..stride], size.Width, Vector128.IsHardwareAccelerated);
            source = source[packedStride..];
            destination = destination[stride..];
        }
    }

    /// <summary>Reads exactly the visible bits in a single row.</summary>
    /// <param name="source">The packed row.</param>
    /// <param name="destination">The RGBA row.</param>
    /// <param name="width">The number of visible pixels.</param>
    /// <param name="vectorize">Whether to expand whole bytes with SIMD.</param>
    internal static void DecodePackedRow(ReadOnlySpan<byte> source, Span<byte> destination, int width, bool vectorize)
    {
        var packedBytes = vectorize ? width / BitsPerByte : 0;
        for (var index = 0; index < packedBytes; index++)
        {
            WritePackedByte(source[index], destination);
            destination = destination[(BitsPerByte * ImageSize.PixelBytes)..];
        }

        source = source[packedBytes..];
        width -= packedBytes * BitsPerByte;
        for (var pixel = 0; pixel < width; pixel++)
        {
            WriteBit(destination, (source[pixel / BitsPerByte] >> (BitsPerByte - 1 - (pixel % BitsPerByte))) & 1);
            destination = destination[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Expands eight PBM pixels to two vectors of opaque RGBA bytes.</summary>
    /// <param name="bits">The eight MSB-first pixels.</param>
    /// <param name="destination">The output starting at the first pixel.</param>
    private static void WritePackedByte(byte bits, Span<byte> destination)
    {
        var replicated = Vector128.Create(bits);
        var upper = Vector128.Equals(replicated & UpperBitMasks, Vector128<byte>.Zero) | NetpbmByteRaster.Opaque;
        var lower = Vector128.Equals(replicated & LowerBitMasks, Vector128<byte>.Zero) | NetpbmByteRaster.Opaque;
        ref var first = ref MemoryMarshal.GetReference(destination);
        upper.StoreUnsafe(ref first);
        lower.StoreUnsafe(ref first, (nuint)Vector128<byte>.Count);
    }

    /// <summary>Maps a PBM polarity bit to an opaque grayscale pixel.</summary>
    /// <param name="destination">The output starting at the pixel.</param>
    /// <param name="bit">Zero for white or one for black.</param>
    private static void WriteBit(Span<byte> destination, int bit)
    {
        var gray = bit == 0 ? byte.MaxValue : (byte)0;
        NetpbmSamples.WritePixel(destination, gray, gray, gray, byte.MaxValue);
    }
}
