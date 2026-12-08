// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Netpbm;

namespace HyperCodecs.Images.Fits;

/// <summary>Validates and compacts opaque grayscale red-green-blue-alpha pixels for byte FITS arrays.</summary>
internal static class FitsGrayscalePixels
{
    /// <summary>The blue component index.</summary>
    private const int Blue = 2;

    /// <summary>The alpha component index.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>Replicates the first component of each pixel to its red-green-blue positions.</summary>
    private static readonly Vector128<byte> GrayIndices =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x04, 0x04, 0x04, 0xFF, 0x08, 0x08, 0x08, 0xFF, 0x0C, 0x0C, 0x0C, 0xFF);

    /// <summary>Compacts the first component of every pixel to the start of a vector.</summary>
    private static readonly Vector128<byte> PackIndices =
        Vector128.Create((byte)0x00, 0x04, 0x08, 0x0C, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>Rejects color or transparency before any output is written.</summary>
    /// <param name="source">The packed RGBA8 raster.</param>
    /// <param name="cancellationToken">Cancels pixel validation.</param>
    /// <exception cref="ArgumentException">A pixel contains colour or transparency.</exception>
    internal static void Validate(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, FitsSampleStorage.BatchBytes);
            if (!IsGray(source[..length]))
            {
                throw new ArgumentException("FITS RGBA encoding requires opaque grayscale pixels.", nameof(source));
            }

            source = source[length..];
        }
    }

    /// <summary>Writes the first component of each validated pixel.</summary>
    /// <param name="source">The packed and validated RGBA8 pixels.</param>
    /// <param name="destination">The exact destination for one byte per pixel.</param>
    internal static void Pack(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            while (source.Length >= Vector128<byte>.Count)
            {
                var redGreenBlueAlpha = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                var packed = Vector128.Shuffle(redGreenBlueAlpha, PackIndices).AsUInt32().GetElement(0);
                MemoryMarshal.Write(destination, in packed);
                source = source[Vector128<byte>.Count..];
                destination = destination[Vector128<uint>.Count..];
            }
        }

        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = source[index * ImageSize.PixelBytes];
        }
    }

    /// <summary>Checks channel equality and opacity in SIMD groups and a scalar tail.</summary>
    /// <param name="source">A group of packed RGBA8 pixels.</param>
    /// <returns>Whether all pixels can be stored exactly.</returns>
    private static bool IsGray(ReadOnlySpan<byte> source)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            while (source.Length >= Vector128<byte>.Count)
            {
                var redGreenBlueAlpha = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                if (!Vector128.EqualsAll(redGreenBlueAlpha, Vector128.Shuffle(redGreenBlueAlpha, GrayIndices) | NetpbmByteRaster.Opaque))
                {
                    return false;
                }

                source = source[Vector128<byte>.Count..];
            }
        }

        while (!source.IsEmpty)
        {
            if (source[0] != source[1] || source[0] != source[Blue] || source[Alpha] != byte.MaxValue)
            {
                return false;
            }

            source = source[ImageSize.PixelBytes..];
        }

        return true;
    }
}
