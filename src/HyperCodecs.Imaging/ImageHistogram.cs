// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Counts how many pixels hold each value of straight red, green, blue, alpha and luminosity. Counting adds to the counts already
/// held, so one histogram can gather several frames; <see cref="Clear"/> starts again. Reuse one histogram to count without allocating.
/// </summary>
[DebuggerDisplay("ImageHistogram {Total} pixels")]
public sealed class ImageHistogram
{
    /// <summary>The counts in one channel.</summary>
    private const int Entries = 256;

    /// <summary>The channels counted: red, green, blue, alpha and luminosity.</summary>
    private const int Channels = 5;

    /// <summary>The index of the luminosity counts.</summary>
    private const int LuminosityChannel = 4;

    /// <summary>The counts, one channel after another.</summary>
    private readonly long[] _counts = new long[Entries * Channels];

    /// <summary>Gets the pixels counted.</summary>
    public long Total { get; private set; }

    /// <summary>Gets the counts of straight red; clear pixels count as 0.</summary>
    public ReadOnlySpan<long> Red => Channel(0);

    /// <summary>Gets the counts of straight green; clear pixels count as 0.</summary>
    public ReadOnlySpan<long> Green => Channel(1);

    /// <summary>Gets the counts of straight blue; clear pixels count as 0.</summary>
    public ReadOnlySpan<long> Blue => Channel(HistogramRows.BlueChannel);

    /// <summary>Gets the counts of alpha.</summary>
    public ReadOnlySpan<long> Alpha => Channel(FramePixel.AlphaIndex);

    /// <summary>Gets the counts of straight luminosity, weighted 0.2126 red, 0.7152 green and 0.0722 blue.</summary>
    public ReadOnlySpan<long> Luminosity => Channel(LuminosityChannel);

    /// <summary>Gets the value below which a fraction of the counted pixels fall.</summary>
    /// <param name="counts">One channel's counts.</param>
    /// <param name="fraction">The fraction, from 0 to 1.</param>
    /// <returns>The smallest value whose running count reaches the fraction, or 0 when nothing was counted.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fraction is outside 0 to 1.</exception>
    public static int Percentile(ReadOnlySpan<long> counts, double fraction)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(fraction, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fraction, 1);
        long total = 0;
        foreach (var count in counts)
        {
            total += count;
        }

        var target = Math.Max(1, (long)Math.Ceiling(total * fraction));
        long running = 0;
        for (var value = 0; value < counts.Length; value++)
        {
            running += counts[value];
            if (running >= target)
            {
                return value;
            }
        }

        return 0;
    }

    /// <summary>Adds a frame's pixels to the counts.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public void Count(ImageFrame frame, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Count(frame.Pixels, frame.Layout, cancellationToken);
    }

    /// <summary>Adds a premultiplied buffer's pixels to the counts.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer.</exception>
    public void Count(ReadOnlySpan<byte> pixels, ImageBufferLayout layout, CancellationToken cancellationToken)
    {
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        for (var row = 0; row < layout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            HistogramRows.Count(FrameLayout.Row(pixels, layout, row), _counts);
        }

        Total += (long)layout.Size.Width * layout.Size.Height;
    }

    /// <summary>Sets every count to zero.</summary>
    public void Clear()
    {
        _counts.AsSpan().Clear();
        Total = 0;
    }

    /// <summary>Gets one channel's counts.</summary>
    /// <param name="channel">The channel.</param>
    /// <returns>The counts.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ReadOnlySpan<long> Channel(int channel) => _counts.AsSpan(channel * Entries, Entries);
}
