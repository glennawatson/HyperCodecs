// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Applies PNG Third Edition §11.3.6.2 frame operations to a straight RGBA8 canvas.</summary>
internal static class PngFrameComposite
{
    /// <summary>The alpha byte of an RGBA8 pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>Selects alpha bytes in a vector of packed RGBA8 pixels.</summary>
    private static readonly Vector128<byte> AlphaMask = Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);

    /// <summary>Chooses the work needed for a frame after accounting for its display and disposal.</summary>
    /// <param name="control">The frame rectangle and operations.</param>
    /// <param name="display">Whether this frame is the displayed result.</param>
    /// <param name="opaque">Whether the image layout guarantees full opacity.</param>
    /// <returns>The row operation needed for this frame.</returns>
    internal static PngRowMode GetMode(in PngFrameControl control, bool display, bool opaque)
    {
        if (!display && control.Disposal != PngFrameControl.Keep)
        {
            return PngRowMode.Validate;
        }

        return control.Blend == PngFrameControl.Source || opaque ? PngRowMode.Copy : PngRowMode.Over;
    }

    /// <summary>Checks whether every pixel has full opacity from the shared layout alone.</summary>
    /// <param name="header">The inherited PNG colour type.</param>
    /// <param name="alpha">The optional tRNS payload.</param>
    /// <returns>Whether OVER has the same result as SOURCE for every pixel.</returns>
    internal static bool IsOpaque(PngHeader header, ReadOnlySpan<byte> alpha) => header.Color switch
    {
        PngHeader.Gray or PngHeader.RedGreenBlue => alpha.IsEmpty,
        PngHeader.Indexed => !alpha.ContainsAnyExcept(byte.MaxValue),
        _ => false,
    };

    /// <summary>Clears the frame rectangle after a background disposal.</summary>
    /// <param name="rectangle">The canvas beginning at the rectangle's first pixel.</param>
    /// <param name="stride">The distance between canvas rows in bytes.</param>
    /// <param name="control">The frame rectangle and operations.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Clear(Span<byte> rectangle, int stride, in PngFrameControl control, CancellationToken cancellationToken)
    {
        var rowBytes = control.Size.Width * ImageSize.PixelBytes;
        for (var y = 0; y < control.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rectangle.Slice(y * stride, rowBytes).Clear();
        }
    }

    /// <summary>Composites a pass row over the corresponding pixels in the canvas.</summary>
    /// <param name="source">The decoded frame row.</param>
    /// <param name="target">The affected span of the canvas row.</param>
    /// <param name="step">The byte distance between output pixels.</param>
    internal static void DrawOver(ReadOnlySpan<byte> source, Span<byte> target, int step)
    {
        if (step != ImageSize.PixelBytes)
        {
            Over(source, target, step);
            return;
        }

        if (Vector128.IsHardwareAccelerated)
        {
            var width = Vector128<byte>.Count;
            while (source.Length >= width)
            {
                var pixels = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                var alphas = pixels & AlphaMask;
                if (Vector128.EqualsAll(alphas, AlphaMask))
                {
                    pixels.StoreUnsafe(ref MemoryMarshal.GetReference(target));
                }
                else if (!Vector128.EqualsAll(alphas, Vector128<byte>.Zero))
                {
                    Over(source[..width], target[..width], ImageSize.PixelBytes);
                }

                source = source[width..];
                target = target[width..];
            }
        }

        Over(source, target, ImageSize.PixelBytes);
    }

    /// <summary>Applies the alpha weights from §13.16 directly to RGBA8 samples, without a colour transform.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="target">The target pixels.</param>
    /// <param name="step">The byte distance between output pixels.</param>
    private static void Over(ReadOnlySpan<byte> source, Span<byte> target, int step)
    {
        var pixels = source.Length / ImageSize.PixelBytes;
        for (var index = 0; index < pixels; index++)
        {
            BlendPixel(source.Slice(index * ImageSize.PixelBytes, ImageSize.PixelBytes), target.Slice(index * step, ImageSize.PixelBytes));
        }
    }

    /// <summary>Blends one pixel, applying alpha weights before rounding each output channel.</summary>
    /// <param name="source">The straight-alpha source pixel.</param>
    /// <param name="target">The straight-alpha destination pixel.</param>
    private static void BlendPixel(ReadOnlySpan<byte> source, Span<byte> target)
    {
        var sourceAlpha = source[Alpha];
        if (sourceAlpha == 0)
        {
            return;
        }

        var targetAlpha = target[Alpha];
        if (sourceAlpha == byte.MaxValue || targetAlpha == 0)
        {
            source.CopyTo(target);
            return;
        }

        var sourceWeight = sourceAlpha * byte.MaxValue;
        var targetWeight = targetAlpha * (byte.MaxValue - sourceAlpha);
        var total = sourceWeight + targetWeight;
        if (Vector128.IsHardwareAccelerated)
        {
            BlendChannels(source, target, (uint)sourceWeight, (uint)targetWeight, (uint)total);
            return;
        }

        for (var channel = 0; channel < Alpha; channel++)
        {
            var weighted = (source[channel] * sourceWeight) + (target[channel] * targetWeight);
            target[channel] = (byte)((weighted + (total >> 1)) / total);
        }

        target[Alpha] = (byte)((total + (byte.MaxValue >> 1)) / byte.MaxValue);
    }

    /// <summary>Computes the three colour quotients and the opacity in a single SIMD division.</summary>
    /// <param name="source">The straight-alpha source pixel.</param>
    /// <param name="target">The straight-alpha destination pixel.</param>
    /// <param name="sourceWeight">The source alpha weight.</param>
    /// <param name="targetWeight">The destination alpha weight.</param>
    /// <param name="total">The combined alpha weight.</param>
    private static void BlendChannels(ReadOnlySpan<byte> source, Span<byte> target, uint sourceWeight, uint targetWeight, uint total)
    {
        var sourceChannels = WidenPixel(source);
        var targetChannels = WidenPixel(target);
        var weighted = (sourceChannels * Vector128.Create(sourceWeight)) + (targetChannels * Vector128.Create(targetWeight));
        var samples = PackedRedGreenBlueAlphaSamples.DivideRound(weighted.WithElement(Alpha, total), Vector128.Create(total, total, total, byte.MaxValue));
        MemoryMarshal.Write(target, PackedRedGreenBlueAlphaSamples.PackChannels(samples));
    }

    /// <summary>Widens the four byte channels of a packed pixel to independent integer lanes.</summary>
    /// <param name="pixel">The source RGBA bytes.</param>
    /// <returns>The widened channel values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<uint> WidenPixel(ReadOnlySpan<byte> pixel) =>
        Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(MemoryMarshal.Read<uint>(pixel)).AsByte()));
}
