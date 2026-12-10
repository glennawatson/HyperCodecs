// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Where each destination pixel of a reorientation comes from, counted in whole pixels: the source index of the destination's first
/// pixel, and how far that index moves for one destination pixel across and one destination row down.
/// </summary>
/// <param name="Start">The source pixel index of the destination's top-left pixel.</param>
/// <param name="Across">The source pixel step for one destination pixel to the right.</param>
/// <param name="Down">The source pixel step for one destination row down.</param>
[DebuggerDisplay("ReorientSteps Start {Start}, Across {Across}, Down {Down}")]
internal readonly record struct ReorientSteps(long Start, long Across, long Down)
{
    /// <summary>Gets a value indicating whether destination rows run along source rows, forwards or backwards.</summary>
    internal bool FollowsRows => Math.Abs(Across) == 1;

    /// <summary>Works out the steps for an area of a source buffer shown with an orientation.</summary>
    /// <param name="area">The source area, inside the buffer.</param>
    /// <param name="rowPixels">The source row pitch in pixels.</param>
    /// <param name="orientation">How the stored pixels are turned or mirrored.</param>
    /// <returns>The steps.</returns>
    internal static ReorientSteps For(ImageRectangle area, int rowPixels, ExifOrientation orientation)
    {
        long row = rowPixels;
        var origin = (area.Y * row) + area.X;
        long lastColumn = area.Width - 1;
        var lastRow = (area.Height - 1) * row;
        return orientation switch
        {
            ExifOrientation.TopRight => new(origin + lastColumn, -1, row),
            ExifOrientation.BottomRight => new(origin + lastColumn + lastRow, -1, -row),
            ExifOrientation.BottomLeft => new(origin + lastRow, 1, -row),
            ExifOrientation.LeftTop => new(origin, row, 1),
            ExifOrientation.RightTop => new(origin + lastRow, -row, 1),
            ExifOrientation.RightBottom => new(origin + lastColumn + lastRow, -row, -1),
            ExifOrientation.LeftBottom => new(origin + lastColumn, row, -1),
            _ => new(origin, 1, row),
        };
    }
}
