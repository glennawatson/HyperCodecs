// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>
/// Adds one row's piece of an edge to the row's signed-area buffer. Each cell gets the change in winding the piece causes at it, so a
/// running sum across the row gives every pixel's exact covered area.
/// </summary>
internal static class ShapeArea
{
    /// <summary>Half, for the trapezoid areas.</summary>
    private const float Half = 0.5F;

    /// <summary>The second cell's area term: one and a half cells from the left of the first.</summary>
    private const float SecondCellReach = 1.5F;

    /// <summary>The cells a piece spans when it touches exactly two pixels.</summary>
    private const int TwoCells = 2;

    /// <summary>The cells of a wide piece outside its run of whole cells: the first two and the last.</summary>
    private const int EndCells = 3;

    /// <summary>
    /// Adds a piece, clipping it at the image's sides: the part left of the image becomes a vertical piece on its left side, which
    /// still winds every pixel to its right, and the part right of it is dropped.
    /// </summary>
    /// <param name="area">The row's buffer, two longer than the image is wide.</param>
    /// <param name="piece">The piece.</param>
    /// <param name="width">The image width.</param>
    /// <param name="touched">The cells written so far, widened to hold this piece's.</param>
    internal static void AddClipped(Span<float> area, in ShapePiece piece, float width, ref ShapeTouched touched)
    {
        var (start, end, height) = piece;
        var low = MathF.Min(start, end);
        var high = MathF.Max(start, end);
        if (low >= 0 && high <= width)
        {
            Add(area, start, end, height, ref touched);
            return;
        }

        if (low >= width)
        {
            return;
        }

        var run = end - start;
        if (float.Abs(run) < float.Epsilon)
        {
            // A vertical piece outside the columns that was not dropped lies left of the image.
            Add(area, 0, 0, height, ref touched);
            return;
        }

        // Where along the piece it crosses each side; the piece is inside between the two, and left of the image before or after the left crossing.
        var atLeft = Math.Clamp(-start / run, 0, 1);
        var atRight = Math.Clamp((width - start) / run, 0, 1);
        var middleFrom = MathF.Min(atLeft, atRight);
        var middleTo = MathF.Max(atLeft, atRight);
        var leftShare = run > 0 ? atLeft : 1 - atLeft;
        if (leftShare > 0)
        {
            Add(area, 0, 0, height * leftShare, ref touched);
        }

        if (middleTo <= middleFrom)
        {
            return;
        }

        var from = Math.Clamp(start + (run * middleFrom), 0, width);
        var to = Math.Clamp(start + (run * middleTo), 0, width);
        Add(area, from, to, height * (middleTo - middleFrom), ref touched);
    }

    /// <summary>Adds a piece that lies within the image's columns.</summary>
    /// <param name="area">The row's buffer.</param>
    /// <param name="start">The piece's column at its upper end.</param>
    /// <param name="end">The piece's column at its lower end.</param>
    /// <param name="height">The piece's height with its winding direction.</param>
    /// <param name="touched">The cells written so far.</param>
    private static void Add(Span<float> area, float start, float end, float height, ref ShapeTouched touched)
    {
        var left = MathF.Min(start, end);
        var right = MathF.Max(start, end);
        var leftFloor = MathF.Floor(left);
        var first = (int)leftFloor;
        var last = (int)MathF.Ceiling(right);
        touched = touched.Widen(first, Math.Max(last, first + 1));
        if (last <= first + 1)
        {
            // The piece stays within one pixel: split its height by where its middle lies.
            var middle = (Half * (start + end)) - leftFloor;
            area[first] += height - (height * middle);
            area[first + 1] += height * middle;
            return;
        }

        var step = 1 / (right - left);
        var leftPart = left - leftFloor;
        var firstArea = Half * step * (1 - leftPart) * (1 - leftPart);
        var rightPart = right - last + 1;
        var lastArea = Half * step * rightPart * rightPart;
        area[first] += height * firstArea;
        if (last == first + TwoCells)
        {
            area[first + 1] += height * (1 - firstArea - lastArea);
        }
        else
        {
            var secondArea = step * (SecondCellReach - leftPart);
            area[first + 1] += height * (secondArea - firstArea);
            var share = height * step;
            for (var cell = first + TwoCells; cell < last - 1; cell++)
            {
                area[cell] += share;
            }

            var before = secondArea + ((last - first - EndCells) * step);
            area[last - 1] += height * (1 - before - lastArea);
        }

        area[last] += height * lastArea;
    }
}
