// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compression;
using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Images.Ktx;

/// <summary>Inflates a selected mipmap level when necessary and decodes its requested image.</summary>
internal static class KtxLevelDecode
{
    /// <summary>Decodes the requested image without renting memory for ordinary textures.</summary>
    /// <param name="source">The complete KTX file.</param>
    /// <param name="destination">The exact packed RGBA output.</param>
    /// <param name="layout">The selected image layout.</param>
    /// <param name="token">Cancels decoding.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, in KtxLayout layout, CancellationToken token)
    {
        var payload = layout.Payload;
        var encoded = KtxBounds.Slice(source, payload.Offset, payload.Length);
        if (payload.Scheme == KtxSupercompression.None)
        {
            KtxRaster.Decode(encoded, destination, layout, token);
            return;
        }

        if (layout.Format.IsRedGreenBlueAlpha8 && layout.Transform.Identity && payload.ExpandedLength == destination.Length)
        {
            Inflate(encoded, destination, payload.Scheme, token);
            return;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(payload.ExpandedLength);
        try
        {
            var expanded = buffer.AsSpan(0, payload.ExpandedLength);
            Inflate(encoded, expanded, payload.Scheme, token);
            KtxRaster.Decode(expanded.Slice(payload.ImageOffset, payload.ImageLength), destination, layout, token);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Inflates a single KTX 2 level as specified in section 3.8.</summary>
    /// <param name="source">The compressed level.</param>
    /// <param name="destination">The exact uncompressed length.</param>
    /// <param name="scheme">The frame format.</param>
    /// <param name="token">Cancels decompression.</param>
    private static void Inflate(ReadOnlySpan<byte> source, Span<byte> destination, KtxSupercompression scheme, CancellationToken token)
    {
        if (scheme == KtxSupercompression.Zlib)
        {
            Zlib.Decode(source, destination, token);
        }
        else
        {
            ZstandardFrames.Decode(source, destination, token);
        }
    }
}
