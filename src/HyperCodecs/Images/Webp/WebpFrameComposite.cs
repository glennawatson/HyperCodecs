// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Webp;

/// <summary>Applies the WebP animation window, blend and disposal operations of RFC 9649 §2.7.1.1.</summary>
internal static class WebpFrameComposite
{
    /// <summary>The alpha component of a packed RGBA8 pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The full alpha weight after multiplying the two byte scales.</summary>
    private const int OpaqueWeight = byte.MaxValue * byte.MaxValue;

    /// <summary>Normalizes the weighted linear sum when the canvas pixel is already opaque.</summary>
    private const double OpaqueScale = 1.0 / (OpaqueWeight * (double)ImageAreaSrgb.LinearMaximum);

    /// <summary>The green channel byte offset.</summary>
    private const int Green = 1;

    /// <summary>The blue channel byte offset.</summary>
    private const int Blue = 2;

    /// <summary>Selects alpha bytes across four packed pixels.</summary>
    private static readonly Vector128<byte> AlphaMask = Vector128.Create((byte)0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF, 0, 0, 0, 0xFF);

    /// <summary>Fills a packed region with the background pixel.</summary>
    /// <param name="output">The canvas or part of a canvas row.</param>
    /// <param name="background">The native word containing the RGBA bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Fill(Span<byte> output, uint background) => MemoryMarshal.Cast<byte, uint>(output).Fill(background);

    /// <summary>Places a rectangle on the canvas using its requested blend mode.</summary>
    /// <param name="source">The tightly packed decoded rectangle.</param>
    /// <param name="canvas">The canvas before the frame.</param>
    /// <param name="frame">The frame placement and blend mode.</param>
    /// <param name="token">Cancels between rows.</param>
    internal static void Draw(ReadOnlySpan<byte> source, Span<byte> canvas, in WebpFrameLayout frame, CancellationToken token)
    {
        var stride = frame.Canvas.Width * ImageSize.PixelBytes;
        var column = frame.X * ImageSize.PixelBytes;
        var rowBytes = frame.Size.Width * ImageSize.PixelBytes;
        var blend = frame.Blend && (frame.Image.Type == WebpChunk.Lossless || frame.Alpha.Type != 0);
        for (var row = 0; row < frame.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var pixels = source.Slice(row * rowBytes, rowBytes);
            var output = canvas.Slice(((row + frame.Y) * stride) + column, rowBytes);
            if (blend)
            {
                Over(pixels, output);
            }
            else
            {
                pixels.CopyTo(output);
            }
        }
    }

    /// <summary>Restores only the frame rectangle to the ANIM background colour.</summary>
    /// <param name="frame">The affected rectangle.</param>
    /// <param name="canvas">The canvas after showing the frame.</param>
    /// <param name="background">The native word containing the RGBA bytes.</param>
    /// <param name="token">Cancels between rows.</param>
    internal static void Dispose(in WebpFrameLayout frame, Span<byte> canvas, uint background, CancellationToken token)
    {
        var stride = frame.Canvas.Width * ImageSize.PixelBytes;
        var column = frame.X * ImageSize.PixelBytes;
        var rowBytes = frame.Size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < frame.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            Fill(canvas.Slice(((row + frame.Y) * stride) + column, rowBytes), background);
        }
    }

    /// <summary>Copies opaque SIMD blocks directly and blends mixed blocks in linear sRGB.</summary>
    /// <param name="source">The decoded row.</param>
    /// <param name="target">The canvas row.</param>
    private static void Over(ReadOnlySpan<byte> source, Span<byte> target)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            var width = Vector128<byte>.Count;
            while (source.Length >= width)
            {
                var pixels = Vector128.LoadUnsafe(in source[0]);
                if (Vector128.EqualsAll(pixels & AlphaMask, AlphaMask))
                {
                    pixels.StoreUnsafe(ref target[0]);
                }
                else
                {
                    BlendPixels(source[..width], target[..width]);
                }

                source = source[width..];
                target = target[width..];
            }
        }

        BlendPixels(source, target);
    }

    /// <summary>Blends the pixels of a mixed-alpha row or scalar tail.</summary>
    /// <param name="source">The decoded RGBA pixels.</param>
    /// <param name="target">The corresponding output pixels.</param>
    private static void BlendPixels(ReadOnlySpan<byte> source, Span<byte> target)
    {
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            BlendPixel(source.Slice(offset, ImageSize.PixelBytes), target.Slice(offset, ImageSize.PixelBytes));
        }
    }

    /// <summary>Composes one straight-alpha pixel using linear sRGB channels.</summary>
    /// <param name="source">The decoded pixel.</param>
    /// <param name="target">The canvas pixel.</param>
    private static void BlendPixel(ReadOnlySpan<byte> source, Span<byte> target)
    {
        var alpha = source[Alpha];
        var targetAlpha = target[Alpha];
        if (alpha == 0)
        {
            if (targetAlpha == 0)
            {
                target.Clear();
            }

            return;
        }

        if (alpha == byte.MaxValue || targetAlpha == 0)
        {
            source.CopyTo(target);
            return;
        }

        var foreground = (ulong)alpha * byte.MaxValue;
        if (targetAlpha == byte.MaxValue)
        {
            BlendRedGreenBlue(source, target, foreground, OpaqueWeight - foreground, OpaqueScale);
            return;
        }

        var background = (ulong)targetAlpha * (uint)(byte.MaxValue - alpha);
        var total = foreground + background;
        BlendRedGreenBlue(source, target, foreground, background, 1.0 / (total * (double)ImageAreaSrgb.LinearMaximum));
        target[Alpha] = (byte)((total + (byte.MaxValue >> 1)) / byte.MaxValue);
    }

    /// <summary>Combines the three decoded channels with the same alpha weights.</summary>
    /// <param name="source">The decoded pixel.</param>
    /// <param name="target">The canvas pixel.</param>
    /// <param name="foreground">The source alpha weight.</param>
    /// <param name="background">The attenuated canvas alpha weight.</param>
    /// <param name="scale">The reciprocal of the total weighted linear white level.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void BlendRedGreenBlue(ReadOnlySpan<byte> source, Span<byte> target, ulong foreground, ulong background, double scale)
    {
        var linear = ImageAreaSrgb.Straight;
        target[0] = IccSrgbTransfer.Encode(((linear[source[0]] * foreground) + (linear[target[0]] * background)) * scale);
        target[Green] = IccSrgbTransfer.Encode(((linear[source[Green]] * foreground) + (linear[target[Green]] * background)) * scale);
        target[Blue] = IccSrgbTransfer.Encode(((linear[source[Blue]] * foreground) + (linear[target[Blue]] * background)) * scale);
    }
}
