// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>Counts one row's straight channel values into a histogram.</summary>
internal static class HistogramRows
{
    /// <summary>The index of the blue counts.</summary>
    internal const int BlueChannel = 2;

    /// <summary>The pixels unpremultiplied at a time, 1 KB on the stack.</summary>
    private const int BlockPixels = 256;

    /// <summary>The counts in one channel.</summary>
    private const int Entries = 256;

    /// <summary>The red weight of luminosity out of 65536: 0.2126.</summary>
    private const int RedWeight = 13_933;

    /// <summary>The green weight of luminosity out of 65536: 0.7152.</summary>
    private const int GreenWeight = 46_871;

    /// <summary>The blue weight of luminosity out of 65536: 0.0722.</summary>
    private const int BlueWeight = 4_732;

    /// <summary>Half of 65536, so the weighted sum rounds to nearest.</summary>
    private const int Rounding = 32_768;

    /// <summary>The shift that divides by 65536.</summary>
    private const int WeightShift = 16;

    /// <summary>The index of the luminosity counts.</summary>
    private const int LuminosityChannel = 4;

    /// <summary>Counts a row, unpremultiplying it in blocks with the same rounding as converting a frame to straight colour.</summary>
    /// <param name="row">The premultiplied row.</param>
    /// <param name="counts">The five channels' counts.</param>
    internal static void Count(ReadOnlySpan<byte> row, Span<long> counts)
    {
        Span<byte> straight = stackalloc byte[BlockPixels * FramePixel.Bytes];
        var red = counts[..Entries];
        var green = counts.Slice(Entries, Entries);
        var blue = counts.Slice(Entries * BlueChannel, Entries);
        var alpha = counts.Slice(Entries * FramePixel.AlphaIndex, Entries);
        var luminosity = counts.Slice(Entries * LuminosityChannel, Entries);
        for (var start = 0; start < row.Length; start += straight.Length)
        {
            var block = straight[..Math.Min(straight.Length, row.Length - start)];
            PremultipliedAlpha.Unpremultiply(row.Slice(start, block.Length), block);
            for (var at = 0; at < block.Length; at += FramePixel.Bytes)
            {
                int r = block[at];
                int g = block[at + 1];
                int b = block[at + BlueChannel];
                red[r]++;
                green[g]++;
                blue[b]++;
                alpha[block[at + FramePixel.AlphaIndex]]++;
                luminosity[((RedWeight * r) + (GreenWeight * g) + (BlueWeight * b) + Rounding) >> WeightShift]++;
            }
        }
    }
}
