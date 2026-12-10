// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>Applies tone tables to premultiplied images, looking up each straight channel value and leaving alpha alone.</summary>
public static class ImageTone
{
    /// <summary>Applies a tone table to a frame.</summary>
    /// <param name="frame">The frame, changed in place.</param>
    /// <param name="table">The table.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    public static void Apply(ImageFrame frame, ImageToneTable table, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Apply(frame.Pixels, frame.Layout, table, cancellationToken);
    }

    /// <summary>Applies a tone table to a premultiplied buffer, leaving row padding alone.</summary>
    /// <param name="pixels">The pixels, changed in place.</param>
    /// <param name="layout">The dimensions and row pitch.</param>
    /// <param name="table">The table.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <exception cref="ArgumentOutOfRangeException">The layout does not fit the buffer.</exception>
    public static void Apply(Span<byte> pixels, ImageBufferLayout layout, ImageToneTable table, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);
        FrameLayout.Validate(layout, pixels.Length, nameof(pixels));
        if (table.IsIdentity)
        {
            return;
        }

        for (var row = 0; row < layout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ToneRows.Apply(FrameLayout.Row(pixels, layout, row), table);
        }
    }
}
