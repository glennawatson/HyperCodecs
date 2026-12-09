// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Images.Netpbm;

/// <summary>Expands full-range byte rasters without per-sample range validation or scaling.</summary>
internal static class NetpbmByteRaster
{
    /// <summary>Fills the alpha slots of four packed RGBA pixels on little- or big-endian systems.</summary>
    internal static readonly Vector128<byte> Opaque =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);

    /// <summary>Duplicates each of four grayscale samples and leaves alpha slots empty.</summary>
    private static readonly Vector128<byte> GrayIndices =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x01, 0x01, 0x01, 0xFF, 0x02, 0x02, 0x02, 0xFF, 0x03, 0x03, 0x03, 0xFF);

    /// <summary>Handles tightly packed byte rasters whose samples already use the full RGBA8 range.</summary>
    /// <param name="source">The validated source raster.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="layout">The raster layout with maximum sample 255.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the layout could use the byte expansion path.</returns>
    internal static bool TryDecode(ReadOnlySpan<byte> source, Span<byte> destination, NetpbmLayout layout, CancellationToken cancellationToken)
    {
        var depth = layout.Tuple switch
        {
            NetpbmTuple.Gray => NetpbmLayout.GrayDepth,
            NetpbmTuple.RedGreenBlue => NetpbmLayout.RedGreenBlueDepth,
            NetpbmTuple.RedGreenBlueAlpha => NetpbmLayout.RedGreenBlueAlphaDepth,
            _ => 0,
        };
        if (depth == 0 || layout.Depth != depth)
        {
            return false;
        }

        var sourceStride = layout.Size.Width * layout.Depth;
        var targetStride = layout.Size.Width * ImageSize.PixelBytes;
        while (!destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DecodeRow(source[..sourceStride], destination[..targetStride], layout.Tuple);
            source = source[sourceStride..];
            destination = destination[targetStride..];
        }

        return true;
    }

    /// <summary>Duplicates each grayscale byte into three colour channels and adds opaque alpha.</summary>
    /// <param name="source">The exact grayscale row.</param>
    /// <param name="destination">The exact RGBA output row.</param>
    /// <param name="vectorize">Whether to use vector instructions before the scalar tail.</param>
    internal static void ExpandGray(ReadOnlySpan<byte> source, Span<byte> destination, bool vectorize)
    {
        if (vectorize)
        {
            while (source.Length >= Vector128<byte>.Count)
            {
                var gray = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                var redGreenBlueAlpha = Vector128.Shuffle(gray, GrayIndices) | Opaque;
                redGreenBlueAlpha.StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[(Vector128<byte>.Count / ImageSize.PixelBytes)..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        while (!source.IsEmpty)
        {
            var gray = source[0];
            NetpbmSamples.WritePixel(destination, gray, gray, gray, byte.MaxValue);
            source = source[1..];
            destination = destination[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Expands a row with a matching storage and sample layout.</summary>
    /// <param name="source">The exact input row.</param>
    /// <param name="destination">The exact RGBA output row.</param>
    /// <param name="tuple">The row's visual layout.</param>
    private static void DecodeRow(ReadOnlySpan<byte> source, Span<byte> destination, NetpbmTuple tuple)
    {
        switch (tuple)
        {
            case NetpbmTuple.Gray:
            {
                ExpandGray(source, destination, Vector128.IsHardwareAccelerated);
                break;
            }

            case NetpbmTuple.RedGreenBlue:
            {
                PngPixelFormat.ExpandRedGreenBlue(source, destination, Vector128.IsHardwareAccelerated);
                break;
            }

            default:
            {
                source.CopyTo(destination);
                break;
            }
        }
    }
}
