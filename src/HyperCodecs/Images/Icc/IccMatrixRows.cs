// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Computes repeated byte-domain tone responses once for long ICC matrix rows.</summary>
internal static class IccMatrixRows
{
    /// <summary>The minimum width at which the RGB response workspace is reused.</summary>
    internal const int MinimumPixels = IccLookupClut.ByteDomain + IccLookupClut.ByteDomain;

    /// <summary>The number of possible packed byte values.</summary>
    private const int Samples = IccLookupClut.ByteDomain;

    /// <summary>The number of packed RGB device channels.</summary>
    private const int Channels = IccLookupClut.PcsChannels;

    /// <summary>Converts an RGB row to XYZ using precomputed entries from its three tone curves.</summary>
    /// <param name="transform">The borrowed RGB profile columns and curves.</param>
    /// <param name="source">The interleaved device RGB8 row.</param>
    /// <param name="destination">An XYZ entry per pixel.</param>
    /// <param name="adjustment">The optional XYZ mapping after the matrix.</param>
    /// <param name="token">Cancels preparation or conversion.</param>
    [SkipLocalsInit]
    internal static void TransformRgb(
        scoped in IccMatrixTransform transform,
        ReadOnlySpan<byte> source,
        Span<IccXyz> destination,
        scoped in IccPcsAdjustment adjustment,
        CancellationToken token)
    {
        var red = transform.FirstColumn;
        var green = transform.GreenColumn;
        var blue = transform.BlueColumn;
        IccRgbMatrix matrix = new(red.Colorant, green.Colorant, blue.Colorant);
        Span<double> codes = stackalloc double[Channels * Samples];
        var r = codes[..Samples];
        var g = codes.Slice(Samples, Samples);
        var b = codes[^Samples..];
        Fill(red.Curve, r, token);
        Fill(green.Curve, g, token);
        Fill(blue.Curve, b, token);
        var pixel = 0;
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var xyz = matrix.Multiply(r[source[0]], g[source[1]], b[source[Channels - 1]]);
            destination[pixel] = adjustment.Apply(xyz);
            source = source[Channels..];
            pixel++;
        }
    }

    /// <summary>Linearizes each byte once and keeps its response in a caller-owned table.</summary>
    /// <param name="curve">The device tone response.</param>
    /// <param name="destination">A full table of normalized byte responses.</param>
    /// <param name="token">Cancels before the table is filled.</param>
    private static void Fill(scoped IccToneCurve curve, Span<double> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = curve.Evaluate(i / (double)byte.MaxValue);
        }
    }
}
