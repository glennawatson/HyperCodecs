// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Ktx;

/// <summary>Copies KTX rasters in cancellable batches without temporary arrays.</summary>
internal static class KtxRasterCopy
{
    /// <summary>The chunk size in bytes.</summary>
    internal const int ChunkLength = 32_768;

    /// <summary>Copies packed bytes into a caller-owned span.</summary>
    /// <param name="source">The packed raster.</param>
    /// <param name="destination">The output raster.</param>
    /// <param name="token">Cancels long copies.</param>
    internal static void Copy(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken token)
    {
        if (!token.CanBeCanceled)
        {
            source.CopyTo(destination);
            return;
        }

        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, ChunkLength);
            source[..length].CopyTo(destination);
            source = source[length..];
            destination = destination[length..];
        }
    }
}
