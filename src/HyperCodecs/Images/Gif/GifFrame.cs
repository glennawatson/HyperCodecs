// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Gif;

/// <summary>Describes an image rectangle within the GIF logical screen.</summary>
/// <param name="Left">The first column.</param>
/// <param name="Top">The first row.</param>
/// <param name="Width">The number of columns.</param>
/// <param name="Height">The number of rows.</param>
/// <param name="Flags">The packed image descriptor flags.</param>
/// <param name="Control">The control data for this image.</param>
internal readonly record struct GifFrame(int Left, int Top, int Width, int Height, byte Flags, GifControl Control)
{
    /// <summary>The bit identifying the GIF four-pass interlace.</summary>
    private const byte InterlaceFlag = 0x40;

    /// <summary>Gets a value indicating whether the rows occur in interlace pass order.</summary>
    internal bool IsInterlaced => (Flags & InterlaceFlag) != 0;

    /// <summary>Checks whether every canvas pixel belongs to this frame.</summary>
    /// <param name="screen">The dimensions of the logical screen.</param>
    /// <returns>Whether the validated rectangle covers the canvas.</returns>
    internal bool Covers(ImageSize screen) => Left == 0 && Top == 0 && Width >= screen.Width && Height >= screen.Height;

    /// <summary>Gets the part of the declared rectangle that fits the screen.</summary>
    /// <param name="screen">The logical screen dimensions.</param>
    /// <returns>The visible rectangle.</returns>
    internal GifFrame ClipToScreen(ImageSize screen)
    {
        var left = Math.Min(Left, screen.Width);
        var top = Math.Min(Top, screen.Height);
        return this with
        {
            Left = left,
            Top = top,
            Width = Math.Min(Width, screen.Width - left),
            Height = Math.Min(Height, screen.Height - top),
        };
    }
}
