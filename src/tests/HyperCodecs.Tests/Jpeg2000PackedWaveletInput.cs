// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Reads synthetic dequantized subbands from the packed plane used by the full-image transform.</summary>
/// <typeparam name="T">The coefficient type.</typeparam>
/// <param name="packed">The original packed coefficient plane.</param>
/// <param name="bounds">The full plane's absolute bounds.</param>
/// <param name="levels">The decomposition count.</param>
internal ref struct Jpeg2000PackedWaveletInput<T>(ReadOnlySpan<T> packed, Jpeg2000Bounds bounds, int levels) : IJpeg2000WaveletRowSource<T>
    where T : unmanaged
{
    /// <summary>The packed coefficient plane.</summary>
    private readonly ReadOnlySpan<T> _packed = packed;

    /// <summary>The original grid before synthesis.</summary>
    private readonly Jpeg2000Bounds _bounds = bounds;

    /// <summary>The number of resolution expansions.</summary>
    private readonly int _levels = levels;

    /// <summary>Gets the number of coefficients requested across all subbands.</summary>
    internal int SamplesRead { readonly get; private set; }

    /// <inheritdoc />
    void IJpeg2000WaveletRowSource<T>.CopyBandRow(int resolution, Jpeg2000Tile.BandKind band, uint row, scoped Span<T> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (destination.IsEmpty)
        {
            return;
        }

        var current = _bounds.Reduce(_levels - resolution);
        var lower = current.Reduce(1);
        var x = band is Jpeg2000Tile.BandKind.Horizontal or Jpeg2000Tile.BandKind.Diagonal ? lower.Size.Width : 0;
        var y = band switch
        {
            Jpeg2000Tile.BandKind.Low => (int)(row - current.Top),
            Jpeg2000Tile.BandKind.Horizontal => (int)(row - lower.Top),
            _ => lower.Size.Height + (int)(row - (current.Top >> 1)),
        };
        _packed.Slice((y * _bounds.Size.Width) + x, destination.Length).CopyTo(destination);
        SamplesRead += destination.Length;
    }
}
