// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Draws shadows and glows beneath layers, darkens corners and masks images. Working memory comes from the shared pool: a shadow
/// uses one buffer the size of its layer plus the blur's reach, and the others one row.
/// </summary>
public static class ImageEffects
{
    /// <summary>How many standard deviations a blur reaches before its weight is negligible.</summary>
    private const float BlurReach = 3;

    /// <summary>Draws a layer's shadow onto a frame, where the layer itself would land; draw the layer afterwards to sit on it.</summary>
    /// <param name="destination">The frame beneath, changed in place.</param>
    /// <param name="layer">The layer whose outline casts the shadow.</param>
    /// <param name="x">Where the layer's left edge lands.</param>
    /// <param name="y">Where the layer's top edge lands.</param>
    /// <param name="shadow">The shadow.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void DrawShadow(ImageFrame destination, ImageFrame layer, int x, int y, in ImageShadow shadow, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(layer);
        DrawShadow(destination.Pixels, destination.Layout, layer.Pixels, layer.Layout, new(x, y, ImageCompositeOptions.Normal), shadow, cancellationToken);
    }

    /// <summary>Draws a layer's shadow onto a premultiplied buffer.</summary>
    /// <param name="destination">The premultiplied pixels beneath, changed in place.</param>
    /// <param name="destinationLayout">The destination's dimensions and row pitch.</param>
    /// <param name="layer">The premultiplied pixels whose outline casts the shadow.</param>
    /// <param name="layerLayout">The layer's dimensions and row pitch.</param>
    /// <param name="placement">Where the layer lands; the shadow is laid with these options and the shadow colour's alpha.</param>
    /// <param name="shadow">The shadow.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">A layout does not fit its buffer, or the deviation is negative, not finite or too large.</exception>
    public static void DrawShadow(
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        ReadOnlySpan<byte> layer,
        ImageBufferLayout layerLayout,
        in ImageLayerPlacement placement,
        in ImageShadow shadow,
        CancellationToken cancellationToken)
    {
        FrameLayout.Validate(destinationLayout, destination.Length, nameof(destination));
        FrameLayout.Validate(layerLayout, layer.Length, nameof(layer));
        if (!float.IsFinite(shadow.Deviation) || shadow.Deviation < 0 || shadow.Deviation > ImageBlur.MaximumDeviation)
        {
            throw new ArgumentOutOfRangeException(nameof(shadow), shadow.Deviation, "The deviation must be from 0 to the blur's maximum.");
        }

        var margin = (int)MathF.Ceiling(shadow.Deviation * BlurReach);
        var size = new ImageSize(layerLayout.Size.Width + margin + margin, layerLayout.Size.Height + margin + margin);
        var scratch = ArrayPool<byte>.Shared.Rent(size.RedGreenBlueAlphaByteCount);
        try
        {
            var pixels = scratch.AsSpan(0, size.RedGreenBlueAlphaByteCount);
            var layout = ImageBufferLayout.Packed(size);
            Outline(pixels, layout, layer, layerLayout, margin, shadow.Color.PremultipliedWord, cancellationToken);
            if (shadow.Deviation > 0)
            {
                ImageBlur.Gaussian(pixels, layout, shadow.Deviation, cancellationToken);
            }

            var landing = new ImageLayerPlacement(placement.X + shadow.OffsetX - margin, placement.Y + shadow.OffsetY - margin, placement.Options);
            ImageComposite.Draw(destination, destinationLayout, pixels, layout, landing, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>Darkens a frame toward its corners.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="vignette">The vignette.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Vignette(ImageFrame frame, in ImageVignette vignette, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Vignette(frame.Pixels, frame.Layout, vignette, cancellationToken);
    }

    /// <summary>Darkens a premultiplied buffer toward its corners. Rows wholly inside the inner circle are skipped.</summary>
    /// <param name="pixels">The pixels, changed in place.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="vignette">The vignette.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer, or a share or the strength is out of range.</exception>
    public static void Vignette(Span<byte> pixels, ImageBufferLayout layout, in ImageVignette vignette, CancellationToken cancellationToken)
    {
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        if (vignette.Inner is not (>= 0 and <= 1) || vignette.Outer is not (>= 0 and <= 1) || vignette.Outer < vignette.Inner || vignette.Strength is not (>= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(vignette), vignette, "The shares and strength must be from 0 to 1, with the outer share at least the inner.");
        }

        var width = layout.Size.Width;
        var amounts = ArrayPool<byte>.Shared.Rent(width);
        try
        {
            var shape = VignetteRows.Prepare(layout.Size, vignette);
            for (var row = 0; row < layout.Size.Height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (VignetteRows.Write(shape, row, amounts.AsSpan(0, width)))
                {
                    MaskRows.Darken(FrameLayout.Row(pixels, layout, row)[..(width * FramePixel.Bytes)], amounts.AsSpan(0, width));
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(amounts);
        }
    }

    /// <summary>Multiplies each pixel of a frame by the alpha of the matching pixel of a mask, so the mask's clear parts become clear.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="mask">The mask, the same size as the frame.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentException">The mask is not the frame's size.</exception>
    public static void Mask(ImageFrame frame, ImageFrame mask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(mask);
        if (frame.Size != mask.Size)
        {
            throw new ArgumentException("The mask must be the frame's size.", nameof(mask));
        }

        var pixels = frame.Pixels;
        var masks = mask.Pixels;
        var rowBytes = frame.Size.Width * FramePixel.Bytes;
        for (var row = 0; row < frame.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MaskRows.ScaleByAlpha(pixels.Slice(row * rowBytes, rowBytes), masks.Slice(row * rowBytes, rowBytes));
        }
    }

    /// <summary>Writes the tinted outline of a layer into a cleared buffer with a margin on every side.</summary>
    /// <param name="pixels">The buffer.</param>
    /// <param name="layout">The buffer's layout.</param>
    /// <param name="layer">The layer pixels.</param>
    /// <param name="layerLayout">The layer's layout.</param>
    /// <param name="margin">The margin.</param>
    /// <param name="color">The premultiplied tint.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void Outline(Span<byte> pixels, ImageBufferLayout layout, ReadOnlySpan<byte> layer, ImageBufferLayout layerLayout, int margin, uint color, CancellationToken cancellationToken)
    {
        pixels.Clear();
        var rowBytes = layerLayout.Size.Width * FramePixel.Bytes;
        for (var row = 0; row < layerLayout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = FrameLayout.Row(pixels, layout, row + margin).Slice(margin * FramePixel.Bytes, rowBytes);
            MaskRows.Tint(target, FrameLayout.Row(layer, layerLayout, row)[..rowBytes], color);
        }
    }
}
