// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Copies a window of a reference plane, repeating the edge samples for the part of the window that lies outside the plane.</summary>
internal static class Mpeg4SampleFetch
{
    /// <summary>Copies a window.</summary>
    /// <param name="plane">The plane samples.</param>
    /// <param name="planeWidth">The width of the plane, which is also its stride.</param>
    /// <param name="planeHeight">The height of the plane.</param>
    /// <param name="origin">Where the window starts.</param>
    /// <param name="width">The width of the window.</param>
    /// <param name="height">The height of the window.</param>
    /// <param name="window">Receives the window with a stride of its width.</param>
    internal static void Copy(
        scoped ReadOnlySpan<byte> plane,
        int planeWidth,
        int planeHeight,
        in Mpeg4WindowOrigin origin,
        int width,
        int height,
        scoped Span<byte> window)
    {
        var columnsInside = origin.Left >= 0 && origin.Left + width <= planeWidth;
        for (var row = 0; row < height; row++)
        {
            var target = window.Slice(row * width, width);
            var sourceRow = Math.Clamp(origin.Top + (row * origin.RowStep), 0, planeHeight - 1);
            var line = plane.Slice(sourceRow * planeWidth, planeWidth);
            if (columnsInside)
            {
                line.Slice(origin.Left, width).CopyTo(target);
                continue;
            }

            for (var column = 0; column < width; column++)
            {
                target[column] = line[Math.Clamp(origin.Left + column, 0, planeWidth - 1)];
            }
        }
    }
}
