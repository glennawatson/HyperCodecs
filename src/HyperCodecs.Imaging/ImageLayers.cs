// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Composites a stack of layers onto a frame, bottom first. All the layers are drawn into one band of rows before the next band, so
/// each band of the destination stays in the processor's second-level cache while every layer passes over it, instead of the whole
/// destination streaming through memory once per layer.
/// </summary>
public static class ImageLayers
{
    /// <summary>The destination bytes in one band, sized to sit in a second-level cache with room for the layers' rows.</summary>
    private const int BandBytes = 256 * 1024;

    /// <summary>Composites layers onto a frame, the first layer lowest.</summary>
    /// <param name="destination">The frame beneath, changed in place.</param>
    /// <param name="layers">The layers.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">An option is unknown, or an opacity is not from 0 to 1.</exception>
    /// <exception cref="ArgumentException">A layer is the destination itself or has no frame.</exception>
    public static void Flatten(ImageFrame destination, ReadOnlySpan<ImageLayer> layers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var pixels = destination.Pixels;
        var layout = destination.Layout;
        foreach (var layer in layers)
        {
            if (layer.Frame is null)
            {
                throw new ArgumentException("Every layer needs a frame.", nameof(layers));
            }

            ImageComposite.Check(pixels, layout, layer.Frame.Pixels, layer.Frame.Layout, layer.Options);
        }

        Flatten(pixels, layout, layers, BandRows(layout.Stride), cancellationToken);
    }

    /// <summary>Composites checked layers band by band.</summary>
    /// <param name="pixels">The destination pixels.</param>
    /// <param name="layout">The destination's layout.</param>
    /// <param name="layers">The layers.</param>
    /// <param name="bandRows">The rows in a band.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Flatten(Span<byte> pixels, ImageBufferLayout layout, ReadOnlySpan<ImageLayer> layers, int bandRows, CancellationToken cancellationToken)
    {
        for (var top = 0; top < layout.Size.Height; top += bandRows)
        {
            var band = new LayerBand(top, Math.Min(layout.Size.Height, top + bandRows));
            foreach (var layer in layers)
            {
                ImageComposite.DrawRows(pixels, layout, layer.Frame.Pixels, layer.Frame.Layout, new(layer.X, layer.Y, layer.Options), band, cancellationToken);
            }
        }
    }

    /// <summary>Gets the rows in a band for a row pitch.</summary>
    /// <param name="stride">The bytes in a row.</param>
    /// <returns>At least one row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int BandRows(int stride) => Math.Max(1, BandBytes / Math.Max(1, stride));
}
