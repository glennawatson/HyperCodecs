// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Inverts the VP8L block color transform.</summary>
internal static class WebpColorTransform
{
    /// <summary>The fractional precision of each signed transform coefficient.</summary>
    private const int CoefficientShift = 5;

    /// <summary>Restores red and blue using the block's signed coefficients.</summary>
    /// <param name="pixels">The encoded image pixels.</param>
    /// <param name="size">The dimensions at the transform.</param>
    /// <param name="table">The decoded transform coefficient image.</param>
    /// <param name="bits">The logarithm of the block edge length.</param>
    /// <param name="cancellationToken">Cancels transform processing.</param>
    internal static void Undo(Span<uint> pixels, ImageSize size, ReadOnlySpan<uint> table, int bits, CancellationToken cancellationToken)
    {
        var tableWidth = WebpEntropy.Blocks(size.Width, bits);
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels.Slice(y * size.Width, size.Width);
            var coefficients = table.Slice((y >> bits) * tableWidth, tableWidth);
            for (var x = 0; x < row.Length; x++)
            {
                row[x] = Restore(row[x], coefficients[x >> bits]);
            }
        }
    }

    /// <summary>Reverses one pixel's color decorrelation.</summary>
    /// <param name="pixel">The coded pixel.</param>
    /// <param name="coefficient">The three signed coefficients stored in its block.</param>
    /// <returns>The original ARGB pixel.</returns>
    private static uint Restore(uint pixel, uint coefficient)
    {
        var green = (sbyte)(pixel >> WebpAlphaRedGreenBlue.GreenShift);
        var red = (byte)((byte)(pixel >> WebpAlphaRedGreenBlue.RedShift) + Delta((sbyte)coefficient, green));
        var blue = (byte)((byte)pixel + Delta((sbyte)(coefficient >> WebpAlphaRedGreenBlue.GreenShift), green)
            + Delta((sbyte)(coefficient >> WebpAlphaRedGreenBlue.RedShift), (sbyte)red));
        return WebpAlphaRedGreenBlue.Pack((byte)(pixel >> WebpAlphaRedGreenBlue.AlphaShift), red, (byte)green, blue);
    }

    /// <summary>Computes the fixed-point adjustment to one component.</summary>
    /// <param name="coefficient">The signed 3.5 coefficient.</param>
    /// <param name="channel">The signed sample.</param>
    /// <returns>The signed adjustment.</returns>
    private static int Delta(int coefficient, int channel) => (coefficient * channel) >> CoefficientShift;
}
