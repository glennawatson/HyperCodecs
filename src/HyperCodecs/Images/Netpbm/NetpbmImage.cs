// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Netpbm;

/// <summary>Decodes the first PBM, PGM, PPM or PAM image in a stream.</summary>
internal static class NetpbmImage
{
    /// <summary>Reads dimensions without decoding the raster.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The image dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        NetpbmHeader.Read(ref source, cancellationToken).Size;

    /// <summary>Decodes the first image into a caller-owned RGBA8 span.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="destination">The output buffer.</param>
    /// <param name="cancellationToken">Cancels parsing or decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer does not fit the image.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var layout = NetpbmHeader.Read(ref source, cancellationToken);
        var length = layout.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        DecodeRaster(source, destination[..length], layout, cancellationToken);
        return layout.Size;
    }

    /// <summary>Dispatches the raster to its byte or text decoder.</summary>
    /// <param name="source">The raster and any following images.</param>
    /// <param name="destination">The exact output span for the first image.</param>
    /// <param name="layout">The first image's layout.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeRaster(ReadOnlySpan<byte> source, Span<byte> destination, NetpbmLayout layout, CancellationToken cancellationToken)
    {
        switch (layout.Kind)
        {
            case NetpbmRasterKind.PlainBitmap:
            {
                NetpbmBitmap.DecodePlain(source, destination, cancellationToken);
                break;
            }

            case NetpbmRasterKind.PackedBitmap:
            {
                NetpbmBitmap.DecodePacked(source, destination, layout.Size, cancellationToken);
                break;
            }

            case NetpbmRasterKind.PlainSamples:
            {
                NetpbmSamples.DecodePlain(source, destination, layout, cancellationToken);
                break;
            }

            default:
            {
                NetpbmSamples.DecodeRaw(source, destination, layout, cancellationToken);
                break;
            }
        }
    }
}
