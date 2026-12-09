// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Applies a <see cref="ImageColorMatrix"/> to premultiplied pixels in one pass.</summary>
public static class ImageColorAdjust
{
    /// <summary>Applies an adjustment to every pixel of a frame.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="matrix">The adjustment.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Apply(ImageFrame frame, in ImageColorMatrix matrix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Apply(frame.Pixels, frame.Layout, matrix, cancellationToken);
    }

    /// <summary>Applies an adjustment to every pixel of a premultiplied buffer, leaving row padding alone.</summary>
    /// <param name="pixels">The premultiplied RGBA pixels, changed in place.</param>
    /// <param name="layout">The buffer's dimensions and row pitch.</param>
    /// <param name="matrix">The adjustment.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer.</exception>
    public static void Apply(Span<byte> pixels, ImageBufferLayout layout, in ImageColorMatrix matrix, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        if (matrix.IsIdentity)
        {
            return;
        }

        var columns = ColorMatrixColumns.From(matrix);
        var wide = Vector256.IsHardwareAccelerated;
        var narrow = Vector128.IsHardwareAccelerated;
        for (var row = 0; row < layout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ColorMatrixRows.Apply(FrameLayout.Row(pixels, layout, row), columns, wide, narrow);
        }
    }
}
