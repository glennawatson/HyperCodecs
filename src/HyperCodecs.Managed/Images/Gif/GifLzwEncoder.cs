// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Encodes row-major palette indices as GIF LZW image data.</summary>
internal static class GifLzwEncoder
{
    /// <summary>The maximum dictionary scratch retained on the stack.</summary>
    internal const int StackSlots = 512;

    /// <summary>Writes GIF89a Appendix F codes with bounded stack scratch.</summary>
    /// <param name="indices">The validated palette index stream.</param>
    /// <param name="size">The positive raster dimensions.</param>
    /// <param name="minimumWidth">The minimum LZW code size.</param>
    /// <param name="destination">The writer positioned at the first image data sub-block.</param>
    /// <param name="cancellationToken">Cancels compression between rows.</param>
    [SkipLocalsInit]
    internal static void Encode(scoped GifEncoderIndices indices, ImageSize size, int minimumWidth, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var slots = GifLzwEncoderDictionary.GetSlotCount(size.Width * size.Height);
        uint[]? rented = null;
        Span<uint> table = slots <= StackSlots ? stackalloc uint[slots] : (rented = ArrayPool<uint>.Shared.Rent(slots)).AsSpan(0, slots);
        try
        {
            EncodeCore(indices, size, minimumWidth, destination, table, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<uint>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Writes the GIF LZW stream using caller-owned dictionary scratch.</summary>
    /// <param name="indices">The validated palette index stream.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="minimumWidth">The minimum LZW code size.</param>
    /// <param name="destination">Receives the image data sub-blocks.</param>
    /// <param name="table">The dictionary slots.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void EncodeCore(
        scoped GifEncoderIndices indices,
        ImageSize size,
        int minimumWidth,
        IBufferWriter<byte> destination,
        scoped Span<uint> table,
        CancellationToken cancellationToken)
    {
        var dictionary = new GifLzwEncoderDictionary(table, minimumWidth);
        scoped GifEncoderBlocks blocks = new(destination);
        blocks.Write(dictionary.ClearCode, minimumWidth + 1);
        var prefix = (int)indices.Read(0);
        var index = 1;
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = row == 0 ? 1 : 0; column < size.Width; column++)
            {
                prefix = dictionary.Append(prefix, indices.Read(index), ref blocks);
                index++;
            }
        }

        dictionary.Finish(prefix, ref blocks);
        blocks.Finish();
    }
}
