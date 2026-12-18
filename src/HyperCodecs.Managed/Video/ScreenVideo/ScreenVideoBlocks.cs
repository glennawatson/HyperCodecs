// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>Decodes the blocks of a Screen Video packet into the picture.</summary>
internal static class ScreenVideoBlocks
{
    /// <summary>The bytes of the size that starts every block.</summary>
    internal const int SizeBytes = sizeof(ushort);

    /// <summary>Decodes every block of the grid, bottom row first and each row left to right.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="reader">The packet, positioned at the first block.</param>
    /// <param name="isKeyPass">Whether the blocks are those of a key picture, whose data later blocks are compressed against.</param>
    /// <param name="cancellationToken">Stops decoding between rows of blocks.</param>
    /// <exception cref="InvalidDataException">A block is not valid.</exception>
    internal static void Decode(ScreenVideoState state, ref ScreenVideoReader reader, bool isKeyPass, CancellationToken cancellationToken)
    {
        var header = state.Geometry;
        for (var row = 0; row < header.Rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < header.Columns; column++)
            {
                DecodeBlock(state, ScreenVideoBlock.At(header, column, row), ref reader, isKeyPass, cancellationToken);
            }
        }
    }

    /// <summary>Decodes one block, if it has data.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="block">Where the block lies.</param>
    /// <param name="reader">The packet, positioned at the block's size.</param>
    /// <param name="isKeyPass">Whether the block belongs to a key picture.</param>
    /// <param name="cancellationToken">Stops decoding.</param>
    private static void DecodeBlock(ScreenVideoState state, in ScreenVideoBlock block, ref ScreenVideoReader reader, bool isKeyPass, CancellationToken cancellationToken)
    {
        var size = reader.ReadSize();
        if (size == 0)
        {
            // A block with no data is unchanged from the picture before.
            return;
        }

        var payload = reader.Take(size);
        if (state.IsVersionTwo)
        {
            DecodeVersionTwo(state, block, payload, isKeyPass, cancellationToken);
        }
        else
        {
            DecodeVersionOne(state, block, payload, cancellationToken);
        }

        ScreenVideoColor.Convert(state, block);
    }

    /// <summary>Decodes a version 1 block, which holds every pixel of the block as zlib data.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="block">Where the block lies.</param>
    /// <param name="payload">The block's zlib data.</param>
    /// <param name="cancellationToken">Stops decoding.</param>
    /// <exception cref="InvalidDataException">The data is not zlib data or holds too few pixels.</exception>
    private static void DecodeVersionOne(ScreenVideoState state, in ScreenVideoBlock block, ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
    {
        var pixels = Expand(state, payload, default, block.Width * block.Height * ScreenVideoPixels.BytesPerPixel, cancellationToken);
        ScreenVideoPixels.WriteTrueColor(state, block, 0, block.Height, pixels);
    }

    /// <summary>Decodes a version 2 block.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="block">Where the block lies.</param>
    /// <param name="payload">The block's bytes after its size: the format byte, the header fields and the zlib data.</param>
    /// <param name="isKeyPass">Whether the block belongs to a key picture.</param>
    /// <param name="cancellationToken">Stops decoding.</param>
    /// <exception cref="InvalidDataException">The block is not valid.</exception>
    private static void DecodeVersionTwo(ScreenVideoState state, in ScreenVideoBlock block, ReadOnlySpan<byte> payload, bool isKeyPass, CancellationToken cancellationToken)
    {
        var format = ScreenVideoBlockFormat.Read(payload, block, state.Geometry);
        if (format.HasDifference)
        {
            CopyFromKeyImage(state, block);
        }

        if (format.Lines == 0)
        {
            return;
        }

        var primer = format.IsPrimed ? PrimerFor(state, format) : default;
        var perPixel = format.IsHybrid ? ScreenVideoPixels.HybridPixelBytes : ScreenVideoPixels.BytesPerPixel;
        var pixels = Expand(state, payload[format.DataOffset..], primer, block.Width * format.Lines * perPixel, cancellationToken);
        if (isKeyPass)
        {
            state.SaveKeyBlock(block.Index(state.Geometry.Columns), pixels);
        }

        WritePixels(state, block, format, pixels);
    }

    /// <summary>Writes a block's expanded pixels into the picture.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="block">Where the block lies.</param>
    /// <param name="format">The block's format.</param>
    /// <param name="pixels">The expanded data.</param>
    /// <exception cref="InvalidDataException">The data holds too few pixels.</exception>
    private static void WritePixels(ScreenVideoState state, in ScreenVideoBlock block, in ScreenVideoBlockFormat format, ReadOnlySpan<byte> pixels)
    {
        if (format.IsHybrid)
        {
            ScreenVideoPixels.WriteHybrid(state, block, format.StartLine, format.Lines, pixels);
        }
        else
        {
            ScreenVideoPixels.WriteTrueColor(state, block, format.StartLine, format.Lines, pixels);
        }
    }

    /// <summary>Starts a block that changes only some lines from the key picture's pixels.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="block">Where the block lies.</param>
    /// <exception cref="InvalidDataException">There is no key picture.</exception>
    private static void CopyFromKeyImage(ScreenVideoState state, in ScreenVideoBlock block)
    {
        if (!state.HasKeyImage)
        {
            throw new InvalidDataException("A Screen Video block is built on a key picture that has not come.");
        }

        ScreenVideoPixels.CopyBlock(state, block, state.KeyCanvas, state.Canvas);
    }

    /// <summary>Finds the data that primes a block.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="format">The block's format, which names the priming block.</param>
    /// <returns>The expanded data of the priming block in the last key picture.</returns>
    /// <exception cref="InvalidDataException">The key picture has no data for the block.</exception>
    private static ReadOnlySpan<byte> PrimerFor(ScreenVideoState state, in ScreenVideoBlockFormat format)
    {
        var primer = state.KeyBlock((format.PrimeRow * state.Geometry.Columns) + format.PrimeColumn);
        return primer.IsEmpty ? throw new InvalidDataException("A Screen Video block is primed with a block that has no data.") : primer;
    }

    /// <summary>Expands a block's zlib data into the scratch buffer.</summary>
    /// <param name="state">The picture.</param>
    /// <param name="compressed">The zlib data.</param>
    /// <param name="primer">The bytes that prime the inflater, or empty.</param>
    /// <param name="limit">The most bytes the block may expand to.</param>
    /// <param name="cancellationToken">Stops expansion.</param>
    /// <returns>The expanded bytes.</returns>
    /// <exception cref="InvalidDataException">The data is not valid or expands past the limit.</exception>
    private static ReadOnlySpan<byte> Expand(ScreenVideoState state, ReadOnlySpan<byte> compressed, ReadOnlySpan<byte> primer, int limit, CancellationToken cancellationToken)
    {
        var written = state.Inflater.Inflate(primer, compressed, state.BlockScratch.AsSpan(0, limit), cancellationToken);
        return state.BlockScratch.AsSpan(0, written);
    }
}
