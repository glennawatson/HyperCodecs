// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images;

/// <summary>Appends encoded image bytes to a writer in bounded requests.</summary>
internal static class ImageBufferWrites
{
    /// <summary>Copies the payload in chunks without requiring one contiguous output span.</summary>
    /// <param name="source">The encoded payload.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="chunkBytes">The positive maximum bytes per request.</param>
    /// <param name="cancellationToken">Cancels before each chunk is appended.</param>
    internal static void Write(ReadOnlySpan<byte> source, IBufferWriter<byte> destination, int chunkBytes, CancellationToken cancellationToken)
    {
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, chunkBytes);
            source[..length].CopyTo(destination.GetSpan(length));
            destination.Advance(length);
            source = source[length..];
        }
    }
}
