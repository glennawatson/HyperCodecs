// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Predicts complete VP8 luma and chroma blocks from reconstructed neighbors.</summary>
internal static class Vp8IntraPrediction
{
    /// <summary>The default value for samples above the frame.</summary>
    internal const byte TopBorder = 127;

    /// <summary>The default value for samples to the left of the frame.</summary>
    internal const byte LeftBorder = 129;

    /// <summary>The average prediction for the top-left macroblock.</summary>
    private const byte Neutral = 128;

    /// <summary>Predicts an entire luma or chroma block.</summary>
    /// <param name="pixels">The reconstructed plane and current output block.</param>
    /// <param name="block">The location of the block.</param>
    /// <param name="mode">The decoded macroblock mode.</param>
    internal static void Predict(Span<byte> pixels, Vp8Block block, Vp8BlockMode mode)
    {
        if (mode == Vp8BlockMode.AveragePredictionMode)
        {
            Fill(pixels, block, AveragePrediction(pixels, block));
            return;
        }

        var corner = Corner(pixels, block);
        for (var y = 0; y < block.Edge; y++)
        {
            var row = pixels.Slice(((block.Y + y) * block.Stride) + block.X, block.Edge);
            var left = Left(pixels, block, y);
            for (var x = 0; x < row.Length; x++)
            {
                var top = Top(pixels, block, x);
                row[x] = mode switch
                {
                    Vp8BlockMode.Vertical => top,
                    Vp8BlockMode.Horizontal => left,
                    _ => Vp8Inverse.Clip(left + top - corner),
                };
            }
        }
    }

    /// <summary>Gets a sample in the reference row above the block.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="block">The current block.</param>
    /// <param name="x">The column relative to the block.</param>
    /// <returns>The reference sample.</returns>
    internal static byte Top(ReadOnlySpan<byte> pixels, Vp8Block block, int x) =>
        block.Y == 0 ? TopBorder : pixels[((block.Y - 1) * block.Stride) + block.X + x];

    /// <summary>Gets a sample in the reference column to the left of the block.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="block">The current block.</param>
    /// <param name="y">The row relative to the block.</param>
    /// <returns>The reference sample.</returns>
    internal static byte Left(ReadOnlySpan<byte> pixels, Vp8Block block, int y) =>
        block.X == 0 ? LeftBorder : pixels[((block.Y + y) * block.Stride) + block.X - 1];

    /// <summary>Gets the reference sample diagonally above the block's first pixel.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="block">The current block.</param>
    /// <returns>The reference sample or its border equivalent.</returns>
    internal static byte Corner(ReadOnlySpan<byte> pixels, Vp8Block block) =>
        block.Y == 0 ? TopBorder : Left(pixels, block, -1);

    /// <summary>Computes the rounded average of the available borders for average prediction.</summary>
    /// <param name="pixels">The reconstructed plane.</param>
    /// <param name="block">The current block.</param>
    /// <returns>The average prediction.</returns>
    private static byte AveragePrediction(ReadOnlySpan<byte> pixels, Vp8Block block)
    {
        var sum = 0;
        var count = 0;
        if (block.Y != 0)
        {
            for (var index = 0; index < block.Edge; index++)
            {
                sum += Top(pixels, block, index);
            }

            count = block.Edge;
        }

        if (block.X != 0)
        {
            for (var index = 0; index < block.Edge; index++)
            {
                sum += Left(pixels, block, index);
            }

            count += block.Edge;
        }

        return count == 0 ? Neutral : (byte)((sum + (count >> 1)) / count);
    }

    /// <summary>Writes a constant prediction into a block.</summary>
    /// <param name="pixels">The destination plane.</param>
    /// <param name="block">The current block.</param>
    /// <param name="prediction">The constant sample.</param>
    private static void Fill(Span<byte> pixels, Vp8Block block, byte prediction)
    {
        for (var y = 0; y < block.Edge; y++)
        {
            pixels.Slice(((block.Y + y) * block.Stride) + block.X, block.Edge).Fill(prediction);
        }
    }
}
