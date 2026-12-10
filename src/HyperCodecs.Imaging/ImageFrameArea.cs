// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// A rectangle of a frame's pixels seen in place, with the frame's own row pitch, so an operation on part of a frame copies nothing.
/// Pass <see cref="Pixels"/> and <see cref="Layout"/> to any operation that takes a buffer and a layout.
/// </summary>
/// <param name="pixels">The pixels from the area's first pixel to its last.</param>
/// <param name="layout">The area's dimensions and the frame's row pitch.</param>
[DebuggerDisplay("ImageFrameArea {Layout.Size} pitch {Layout.Stride}")]
public readonly ref struct ImageFrameArea(Span<byte> pixels, ImageBufferLayout layout)
{
    /// <summary>Gets the pixels from the area's first pixel to its last; bytes between the area's rows belong to the rest of the frame.</summary>
    public Span<byte> Pixels { get; } = pixels;

    /// <summary>Gets the area's dimensions and the frame's row pitch.</summary>
    public ImageBufferLayout Layout { get; } = layout;

    /// <summary>Gets the area's dimensions.</summary>
    public ImageSize Size => Layout.Size;

    /// <summary>Views a rectangle of a buffer in place.</summary>
    /// <param name="pixels">The buffer's pixels.</param>
    /// <param name="layout">The buffer's dimensions and row pitch.</param>
    /// <param name="area">The rectangle, which is clipped to the buffer.</param>
    /// <returns>The view, empty when the rectangle misses the buffer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer.</exception>
    public static ImageFrameArea Of(Span<byte> pixels, ImageBufferLayout layout, ImageRectangle area)
    {
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        var clipped = FrameArea.Clip(area, layout.Size);
        if (clipped.Width == 0)
        {
            return default;
        }

        var start = (clipped.Y * layout.Stride) + (clipped.X * FramePixel.Bytes);
        var length = ((clipped.Height - 1) * layout.Stride) + (clipped.Width * FramePixel.Bytes);
        return new(pixels.Slice(start, length), new(new(clipped.Width, clipped.Height), layout.Stride));
    }

    /// <summary>Gets one row of the area.</summary>
    /// <param name="row">The row, from 0 at the top.</param>
    /// <returns>The row's pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the area.</exception>
    public Span<byte> GetRow(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Size.Height);
        return FrameLayout.Row(Pixels, Layout, row);
    }
}
