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
    /// <exception cref="ArgumentOutOfRangeException">
    /// The layout does not fit the buffer, a coefficient or offset is not a finite number, or the alpha factor is outside 0 to 1.
    /// </exception>
    public static void Apply(Span<byte> pixels, ImageBufferLayout layout, in ImageColorMatrix matrix, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        CheckMatrix(matrix);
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

    /// <summary>
    /// Throws unless every coefficient and offset is finite and the alpha factor is within 0 to 1. Larger alpha would wrap when narrowed to a
    /// byte, and NaN clamps differently on each processor.
    /// </summary>
    /// <param name="matrix">The adjustment.</param>
    /// <exception cref="ArgumentOutOfRangeException">The matrix has a value that cannot be applied.</exception>
    private static void CheckMatrix(in ImageColorMatrix matrix)
    {
        if (!float.IsFinite(matrix.Alpha) || matrix.Alpha < 0 || matrix.Alpha > 1 || !IsFinite(matrix.Red) || !IsFinite(matrix.Green) || !IsFinite(matrix.Blue))
        {
            throw new ArgumentOutOfRangeException(nameof(matrix), matrix, "Every coefficient must be finite and the alpha factor must be from 0 to 1.");
        }
    }

    /// <summary>Gets a value indicating whether every value of a row is finite.</summary>
    /// <param name="row">The row.</param>
    /// <returns><see langword="true"/> when every value is finite.</returns>
    private static bool IsFinite(ImageColorRow row) =>
        float.IsFinite(row.Red) && float.IsFinite(row.Green) && float.IsFinite(row.Blue) && float.IsFinite(row.Offset);
}
