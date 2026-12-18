// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Dds;

namespace HyperCodecs.Images.Ktx;

/// <summary>Writes the RGBA8 or BC7 payload shared by KTX 1 and KTX 2.</summary>
internal static class KtxImagePayload
{
    /// <summary>Gets the number of bytes stored for one BC7 block.</summary>
    internal const int BlockBytes = sizeof(ulong) + sizeof(ulong);

    /// <summary>Gets the stored level size, rounding compressed dimensions up to whole blocks.</summary>
    /// <param name="size">The validated texture dimensions.</param>
    /// <param name="bc7">Whether the payload uses BC7.</param>
    /// <returns>The encoded level size.</returns>
    internal static uint GetLength(ImageSize size, bool bc7) => bc7
        ? (uint)DdsMipmapLayout.BlockCount(size.Width) * (uint)DdsMipmapLayout.BlockCount(size.Height) * BlockBytes
        : (uint)size.RedGreenBlueAlphaByteCount;

    /// <summary>Streams packed pixels or compressed blocks to the output.</summary>
    /// <param name="pixels">The tightly packed input RGBA pixels.</param>
    /// <param name="size">The validated texture dimensions.</param>
    /// <param name="bc7">Whether the payload uses BC7.</param>
    /// <param name="output">The file writer.</param>
    /// <param name="token">Cancels writing.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, ImageSize size, bool bc7, IBufferWriter<byte> output, CancellationToken token)
    {
        if (bc7)
        {
            DdsBlockWriter.Write(pixels, size, DdsBlockFormat.Bc7, output, token);
        }
        else
        {
            ImageBufferWrites.Write(pixels, output, KtxRasterCopy.ChunkLength, token);
        }
    }
}
