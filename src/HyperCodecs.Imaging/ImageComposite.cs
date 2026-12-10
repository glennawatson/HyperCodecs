// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Composites one premultiplied image onto another with any W3C blend mode and Porter-Duff operator. Only the pixels the layer covers
/// change; the layer may hang off any edge.
/// </summary>
public static class ImageComposite
{
    /// <summary>Composites a frame onto another.</summary>
    /// <param name="destination">The frame beneath, changed in place.</param>
    /// <param name="layer">The frame composited onto it.</param>
    /// <param name="x">Where the layer's left edge lands.</param>
    /// <param name="y">Where the layer's top edge lands.</param>
    /// <param name="options">The blend, the operator and the opacity.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Draw(ImageFrame destination, ImageFrame layer, int x, int y, in ImageCompositeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(layer);
        Draw(destination.Pixels, destination.Layout, layer.Pixels, layer.Layout, new(x, y, options), cancellationToken);
    }

    /// <summary>Composites a premultiplied buffer onto another, leaving row padding and every pixel the layer does not cover alone.</summary>
    /// <param name="destination">The premultiplied pixels beneath, changed in place.</param>
    /// <param name="destinationLayout">The destination's dimensions and row pitch.</param>
    /// <param name="layer">The premultiplied pixels composited onto them, not in the same memory.</param>
    /// <param name="layerLayout">The layer's dimensions and row pitch.</param>
    /// <param name="placement">Where the layer lands and how it is composited.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">A layout does not fit its buffer, an option is unknown, or the opacity is not from 0 to 1.</exception>
    /// <exception cref="ArgumentException">The two buffers overlap.</exception>
    public static void Draw(
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        ReadOnlySpan<byte> layer,
        ImageBufferLayout layerLayout,
        in ImageLayerPlacement placement,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Check(destination, destinationLayout, layer, layerLayout, placement.Options);
        DrawRows(destination, destinationLayout, layer, layerLayout, placement, new(0, destinationLayout.Size.Height), cancellationToken);
    }

    /// <summary>Throws unless a layer can be composited onto a destination.</summary>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="destinationLayout">The destination's layout.</param>
    /// <param name="layer">The layer pixels.</param>
    /// <param name="layerLayout">The layer's layout.</param>
    /// <param name="options">The blend, the operator and the opacity.</param>
    /// <exception cref="ArgumentOutOfRangeException">A layout does not fit its buffer, an option is unknown, or the opacity is not from 0 to 1.</exception>
    /// <exception cref="ArgumentException">The two buffers overlap.</exception>
    internal static void Check(ReadOnlySpan<byte> destination, ImageBufferLayout destinationLayout, ReadOnlySpan<byte> layer, ImageBufferLayout layerLayout, in ImageCompositeOptions options)
    {
        FrameLayout.Validate(destinationLayout, destination.Length, nameof(destination));
        FrameLayout.Validate(layerLayout, layer.Length, nameof(layer));
        CheckOptions(options);
        if (destination.Overlaps(layer))
        {
            throw new ArgumentException("The layer and the destination must not share memory.", nameof(layer));
        }
    }

    /// <summary>Composites the part of a checked layer that falls within a band of destination rows.</summary>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="destinationLayout">The destination's layout.</param>
    /// <param name="layer">The layer pixels.</param>
    /// <param name="layerLayout">The layer's layout.</param>
    /// <param name="placement">Where the layer lands and how it is composited.</param>
    /// <param name="band">The destination rows drawn.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void DrawRows(
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        ReadOnlySpan<byte> layer,
        ImageBufferLayout layerLayout,
        in ImageLayerPlacement placement,
        LayerBand band,
        CancellationToken cancellationToken)
    {
        var area = FrameArea.Clip(new(placement.X, placement.Y, layerLayout.Size.Width, layerLayout.Size.Height), destinationLayout.Size);
        var top = Math.Max(area.Y, band.Top);
        var bottom = Math.Min(area.Y + area.Height, band.Bottom);
        var rowBytes = area.Width * FramePixel.Bytes;
        var left = (area.X - placement.X) * FramePixel.Bytes;
        var options = placement.Options;
        for (var row = top; row < bottom; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var below = destination.Slice((row * destinationLayout.Stride) + (area.X * FramePixel.Bytes), rowBytes);
            var above = layer.Slice(((row - placement.Y) * layerLayout.Stride) + left, rowBytes);
            CompositeRows.Apply(below, above, options);
        }
    }

    /// <summary>Throws unless the options can be applied.</summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentOutOfRangeException">The blend or operator is unknown, or the opacity is not from 0 to 1.</exception>
    private static void CheckOptions(in ImageCompositeOptions options)
    {
        if (options.Blend is < ImageLayerBlend.Normal or > ImageLayerBlend.Luminosity)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Blend, "Unknown blend.");
        }

        if (options.Operator is < ImageCompositeOperator.Clear or > ImageCompositeOperator.Lighter)
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Operator, "Unknown composite operator.");
        }

        if (options.Opacity is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Opacity, "The opacity must be from 0 to 1.");
        }
    }
}
