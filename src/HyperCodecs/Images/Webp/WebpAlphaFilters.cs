// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Webp;

/// <summary>Reverses the RFC 9649 alpha predictors into packed RGBA8 pixels.</summary>
internal static class WebpAlphaFilters
{
    /// <summary>The vertical predictor identifier.</summary>
    private const int VerticalFilter = 2;

    /// <summary>The alpha component's position in a packed pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>Clears alpha and preserves RGB when merging four pixels.</summary>
    private static readonly Vector128<byte> RedGreenBlueMask = Vector128.Create(~WebpAlphaRedGreenBlue.Black).AsByte();

    /// <summary>Places four raw samples into their alpha byte lanes.</summary>
    private static readonly Vector128<byte> ScatterAlpha = Vector128.Create((byte)0x80, 0x80, 0x80, 0x00, 0x80, 0x80, 0x80, 0x01, 0x80, 0x80, 0x80, 0x02, 0x80, 0x80, 0x80, 0x03);

    /// <summary>Applies the alpha residuals and modulo-256 predictors from RFC 9649 §2.7.1.2.</summary>
    /// <param name="residuals">The decoded residual for each pixel.</param>
    /// <param name="size">The dimensions of the frame.</param>
    /// <param name="filter">The two-bit predictor method.</param>
    /// <param name="output">The frame's packed RGBA pixels.</param>
    /// <param name="cancellationToken">Cancels processing between rows.</param>
    internal static void Apply(ReadOnlySpan<byte> residuals, ImageSize size, int filter, Span<byte> output, CancellationToken cancellationToken)
    {
        var stride = size.Width * ImageSize.PixelBytes;
        ReadOnlySpan<byte> above = default;
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var encoded = residuals.Slice(row * size.Width, size.Width);
            var target = output.Slice(row * stride, stride);
            ApplyRow(encoded, above, filter, target);
            above = target;
        }
    }

    /// <summary>Chooses the predictor, handling the edge rules once per row.</summary>
    /// <param name="encoded">The row's alpha residuals.</param>
    /// <param name="above">The reconstructed preceding row, if present.</param>
    /// <param name="filter">The two-bit predictor method.</param>
    /// <param name="target">The RGBA row receiving alpha.</param>
    private static void ApplyRow(ReadOnlySpan<byte> encoded, ReadOnlySpan<byte> above, int filter, Span<byte> target)
    {
        if (filter == 0)
        {
            Copy(encoded, default, target);
            return;
        }

        if (above.IsEmpty || filter == 1)
        {
            UnfilterHorizontal(encoded, target, above.IsEmpty ? (byte)0 : above[Alpha]);
            return;
        }

        if (filter == VerticalFilter)
        {
            Copy(encoded, above, target);
            return;
        }

        UnfilterGradient(encoded, above, target);
    }

    /// <summary>Copies raw samples or adds the alpha lanes of the row immediately above.</summary>
    /// <param name="encoded">The raw sample or residual bytes.</param>
    /// <param name="above">The preceding row for vertical prediction, otherwise empty.</param>
    /// <param name="target">The RGBA row receiving alpha.</param>
    private static void Copy(ReadOnlySpan<byte> encoded, ReadOnlySpan<byte> above, Span<byte> target)
    {
        var index = 0;
        if (BitConverter.IsLittleEndian && Vector128.IsHardwareAccelerated)
        {
            index = CopyVectors(encoded, above, target);
        }

        var offset = (index * ImageSize.PixelBytes) + Alpha;
        for (; index < encoded.Length; index++, offset += ImageSize.PixelBytes)
        {
            var predictor = above.IsEmpty ? 0 : above[offset];
            target[offset] = (byte)(encoded[index] + predictor);
        }
    }

    /// <summary>Merges one group of four alpha bytes per vector.</summary>
    /// <param name="encoded">The raw sample or residual bytes.</param>
    /// <param name="above">The preceding row for vertical prediction, otherwise empty.</param>
    /// <param name="target">The RGBA row receiving alpha.</param>
    /// <returns>The number of samples written.</returns>
    private static int CopyVectors(ReadOnlySpan<byte> encoded, ReadOnlySpan<byte> above, Span<byte> target)
    {
        var offset = 0;
        var index = 0;
        for (; index <= encoded.Length - sizeof(uint); index += sizeof(uint), offset += Vector128<byte>.Count)
        {
            var packed = Vector128.CreateScalar(BinaryPrimitives.ReadUInt32LittleEndian(encoded[index..]));
            var alpha = Vector128.Shuffle(packed.AsByte(), ScatterAlpha);
            if (!above.IsEmpty)
            {
                alpha += Vector128.LoadUnsafe(in above[offset]) & ~RedGreenBlueMask;
            }

            var color = Vector128.LoadUnsafe(in target[offset]) & RedGreenBlueMask;
            (color | alpha).StoreUnsafe(ref target[offset]);
        }

        return index;
    }

    /// <summary>Restores each sample relative to its left neighbour.</summary>
    /// <param name="encoded">The residual bytes.</param>
    /// <param name="target">The RGBA row receiving alpha.</param>
    /// <param name="left">The initial predictor from the previous row, or zero.</param>
    private static void UnfilterHorizontal(ReadOnlySpan<byte> encoded, Span<byte> target, byte left)
    {
        var offset = Alpha;
        foreach (var value in encoded)
        {
            left = (byte)(left + value);
            target[offset] = left;
            offset += ImageSize.PixelBytes;
        }
    }

    /// <summary>Restores alpha using the clamped left-plus-top-minus-top-left gradient.</summary>
    /// <param name="encoded">The residual bytes for a row after the first.</param>
    /// <param name="above">The preceding RGBA row.</param>
    /// <param name="target">The RGBA row receiving alpha.</param>
    private static void UnfilterGradient(ReadOnlySpan<byte> encoded, ReadOnlySpan<byte> above, Span<byte> target)
    {
        var offset = Alpha;
        var upperLeft = above[Alpha];
        var left = upperLeft;
        foreach (var value in encoded)
        {
            var upper = above[offset];
            var predicted = Math.Clamp(left + upper - upperLeft, 0, byte.MaxValue);
            left = (byte)(predicted + value);
            target[offset] = left;
            upperLeft = upper;
            offset += ImageSize.PixelBytes;
        }
    }
}
