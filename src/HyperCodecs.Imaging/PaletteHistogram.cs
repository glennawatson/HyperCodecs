// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// Counts an image's colours into a 32 by 32 by 32 histogram and cuts it into boxes by median cut: the box with the most pixels times
/// its longest side is split at the median of that side, until there are enough boxes. Each box's colour is the mean of its pixels.
/// </summary>
internal static class PaletteHistogram
{
    /// <summary>The cells along each axis.</summary>
    internal const int Side = 32;

    /// <summary>The cells in the histogram.</summary>
    internal const int Cells = Side * Side * Side;

    /// <summary>The smallest alpha counted as opaque.</summary>
    internal const int OpaqueFrom = 128;

    /// <summary>The bits dropped from a channel to find its cell.</summary>
    private const int CellShift = 3;

    /// <summary>The bits of one axis in a cell index.</summary>
    private const int AxisBits = 5;

    /// <summary>The blue axis.</summary>
    private const int BlueAxis = 2;

    /// <summary>The shift that turns a product with a reciprocal into a quotient: 16 bits of numerator and 8 of divisor.</summary>
    private const int ReciprocalShift = 24;

    /// <summary>Each alpha's reciprocal, worked out once and never changed, for dividing without a division instruction.</summary>
    private static readonly ulong[] Reciprocals = MakeReciprocals();

    /// <summary>Counts the pixels at least half opaque into the bins, by their straight colour.</summary>
    /// <param name="pixels">The premultiplied pixels.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="bins">The cleared bins, <see cref="Cells"/> long.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>Whether any pixel is less than half opaque.</returns>
    internal static bool Count(ReadOnlySpan<byte> pixels, ImageBufferLayout layout, Span<PaletteBin> bins, CancellationToken cancellationToken)
    {
        var hasClear = false;
        var rowBytes = layout.Size.Width * FramePixel.Bytes;
        for (var row = 0; row < layout.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = FrameLayout.Row(pixels, layout, row)[..rowBytes];
            for (var at = 0; at < line.Length; at += FramePixel.Bytes)
            {
                var alpha = line[at + FramePixel.AlphaIndex];
                if (alpha < OpaqueFrom)
                {
                    hasClear = true;
                    continue;
                }

                var color = Straight(line.Slice(at, FramePixel.Bytes), alpha);
                ref var bin = ref bins[Index(color.Red >> CellShift, color.Green >> CellShift, color.Blue >> CellShift)];
                bin = new(bin.Count + 1, bin.Red + color.Red, bin.Green + color.Green, bin.Blue + color.Blue);
            }
        }

        return hasClear;
    }

    /// <summary>Cuts the counted colours into at most a number of boxes.</summary>
    /// <param name="bins">The counted bins.</param>
    /// <param name="boxes">The boxes, as long as the most wanted.</param>
    /// <returns>The boxes made, zero when no pixel was counted.</returns>
    internal static int Cut(ReadOnlySpan<PaletteBin> bins, Span<PaletteBox> boxes)
    {
        var whole = Tighten(bins, new(new(0, 0, 0), new(Side - 1, Side - 1, Side - 1), 0));
        if (whole.Count == 0)
        {
            return 0;
        }

        boxes[0] = whole;
        var count = 1;
        while (count < boxes.Length)
        {
            var chosen = Largest(boxes[..count]);
            if (chosen < 0)
            {
                break;
            }

            var low = Split(bins, boxes[chosen], out var high);
            boxes[chosen] = low;
            boxes[count] = high;
            count++;
        }

        return count;
    }

    /// <summary>Gets each box's mean colour as a straight opaque RGBA word.</summary>
    /// <param name="bins">The counted bins.</param>
    /// <param name="boxes">The boxes.</param>
    /// <returns>The colours.</returns>
    internal static uint[] Colors(ReadOnlySpan<PaletteBin> bins, ReadOnlySpan<PaletteBox> boxes)
    {
        var colors = new uint[boxes.Length];
        for (var index = 0; index < boxes.Length; index++)
        {
            var sum = Sum(bins, boxes[index]);
            var half = sum.Count >> 1;
            colors[index] = new ImageColor(
                (byte)((sum.Red + half) / sum.Count),
                (byte)((sum.Green + half) / sum.Count),
                (byte)((sum.Blue + half) / sum.Count),
                byte.MaxValue).PremultipliedWord;
        }

        return colors;
    }

    /// <summary>Gets a pixel's straight colour.</summary>
    /// <param name="pixel">The premultiplied pixel.</param>
    /// <param name="alpha">Its alpha, not zero.</param>
    /// <returns>The straight colour.</returns>
    internal static ImageColor Straight(ReadOnlySpan<byte> pixel, int alpha)
    {
        if (alpha == byte.MaxValue)
        {
            return new(pixel[0], pixel[1], pixel[FramePixel.AlphaIndex - 1], byte.MaxValue);
        }

        var half = alpha >> 1;
        var reciprocal = Reciprocals[alpha];
        return new(
            Divide((pixel[0] * byte.MaxValue) + half, reciprocal),
            Divide((pixel[1] * byte.MaxValue) + half, reciprocal),
            Divide((pixel[FramePixel.AlphaIndex - 1] * byte.MaxValue) + half, reciprocal),
            byte.MaxValue);
    }

    /// <summary>Divides by multiplying with a reciprocal, which is exact for numerators below 2^16 and divisors up to 2^8.</summary>
    /// <param name="numerator">The numerator, below 2^16.</param>
    /// <param name="reciprocal">The divisor's reciprocal from <see cref="Reciprocals"/>.</param>
    /// <returns>The quotient, capped at 255.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte Divide(int numerator, ulong reciprocal) => (byte)Math.Min(byte.MaxValue, ((ulong)numerator * reciprocal) >> ReciprocalShift);

    /// <summary>Works out each divisor's reciprocal, rounded up so the product's floor is the exact quotient.</summary>
    /// <returns>The reciprocals; entry zero is unused.</returns>
    private static ulong[] MakeReciprocals()
    {
        var table = new ulong[byte.MaxValue + 1];
        for (var divisor = 1; divisor < table.Length; divisor++)
        {
            table[divisor] = ((1UL << ReciprocalShift) + (ulong)divisor - 1) / (ulong)divisor;
        }

        return table;
    }

    /// <summary>Gets a cell's index.</summary>
    /// <param name="red">The red cell.</param>
    /// <param name="green">The green cell.</param>
    /// <param name="blue">The blue cell.</param>
    /// <returns>The index.</returns>
    private static int Index(int red, int green, int blue) => (((red << AxisBits) | green) << AxisBits) | blue;

    /// <summary>Finds the box to split next: the most pixels times the longest side.</summary>
    /// <param name="boxes">The boxes.</param>
    /// <returns>The box, or -1 when every box is a single cell.</returns>
    private static int Largest(ReadOnlySpan<PaletteBox> boxes)
    {
        var chosen = -1;
        var best = 0L;
        for (var index = 0; index < boxes.Length; index++)
        {
            var score = boxes[index].Count * Longest(boxes[index]);
            if (score <= best)
            {
                continue;
            }

            best = score;
            chosen = index;
        }

        return chosen;
    }

    /// <summary>Gets a box's longest side, in cells less one.</summary>
    /// <param name="box">The box.</param>
    /// <returns>The side.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Longest(in PaletteBox box) =>
        Math.Max(box.High.Red - box.Low.Red, Math.Max(box.High.Green - box.Low.Green, box.High.Blue - box.Low.Blue));

    /// <summary>Splits a box across its longest side at the median of its pixels.</summary>
    /// <param name="bins">The counted bins.</param>
    /// <param name="box">The box, longer than one cell on some side.</param>
    /// <param name="high">The upper half.</param>
    /// <returns>The lower half.</returns>
    private static PaletteBox Split(ReadOnlySpan<PaletteBin> bins, in PaletteBox box, out PaletteBox high)
    {
        var axis = Axis(box);
        var low = Start(box.Low, axis);
        var top = Start(box.High, axis);
        var half = box.Count >> 1;
        var seen = 0L;
        var cut = low;
        for (; cut < top - 1; cut++)
        {
            seen += Sum(bins, Slab(box, axis, cut)).Count;
            if (seen >= half)
            {
                break;
            }
        }

        high = Tighten(bins, new(With(box.Low, axis, cut + 1), box.High, 0));
        return Tighten(bins, new(box.Low, With(box.High, axis, cut), 0));
    }

    /// <summary>Gets the axis of a box's longest side.</summary>
    /// <param name="box">The box.</param>
    /// <returns>0 for red, 1 for green, 2 for blue.</returns>
    private static int Axis(in PaletteBox box)
    {
        var red = box.High.Red - box.Low.Red;
        var green = box.High.Green - box.Low.Green;
        var blue = box.High.Blue - box.Low.Blue;
        if (red >= green && red >= blue)
        {
            return 0;
        }

        return green >= blue ? 1 : BlueAxis;
    }

    /// <summary>Gets a cell's position on an axis.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The position.</returns>
    private static int Start(PaletteCell cell, int axis) => axis switch
    {
        0 => cell.Red,
        1 => cell.Green,
        _ => cell.Blue,
    };

    /// <summary>Gets a cell with its position on one axis replaced.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="axis">The axis.</param>
    /// <param name="value">The new position.</param>
    /// <returns>The moved cell.</returns>
    private static PaletteCell With(PaletteCell cell, int axis, int value) => axis switch
    {
        0 => cell with { Red = value },
        1 => cell with { Green = value },
        _ => cell with { Blue = value },
    };

    /// <summary>Gets the one-cell-thick slab of a box at a position on an axis.</summary>
    /// <param name="box">The box.</param>
    /// <param name="axis">The axis.</param>
    /// <param name="at">The position.</param>
    /// <returns>The slab.</returns>
    private static PaletteBox Slab(in PaletteBox box, int axis, int at) => new(With(box.Low, axis, at), With(box.High, axis, at), 0);

    /// <summary>Shrinks a box to the cells that hold pixels and counts them.</summary>
    /// <param name="bins">The counted bins.</param>
    /// <param name="box">The box.</param>
    /// <returns>The tight box; a box holding nothing keeps its bounds and a zero count.</returns>
    private static PaletteBox Tighten(ReadOnlySpan<PaletteBin> bins, in PaletteBox box)
    {
        var low = new PaletteCell(Side, Side, Side);
        var high = new PaletteCell(-1, -1, -1);
        var count = 0L;
        for (var red = box.Low.Red; red <= box.High.Red; red++)
        {
            for (var green = box.Low.Green; green <= box.High.Green; green++)
            {
                for (var blue = box.Low.Blue; blue <= box.High.Blue; blue++)
                {
                    var found = bins[Index(red, green, blue)].Count;
                    if (found == 0)
                    {
                        continue;
                    }

                    count += found;
                    low = new(Math.Min(low.Red, red), Math.Min(low.Green, green), Math.Min(low.Blue, blue));
                    high = new(Math.Max(high.Red, red), Math.Max(high.Green, green), Math.Max(high.Blue, blue));
                }
            }
        }

        return count == 0 ? box : new(low, high, count);
    }

    /// <summary>Adds up the bins in a box.</summary>
    /// <param name="bins">The counted bins.</param>
    /// <param name="box">The box.</param>
    /// <returns>The totals.</returns>
    private static PaletteBin Sum(ReadOnlySpan<PaletteBin> bins, in PaletteBox box)
    {
        var total = default(PaletteBin);
        for (var red = box.Low.Red; red <= box.High.Red; red++)
        {
            for (var green = box.Low.Green; green <= box.High.Green; green++)
            {
                var run = bins.Slice(Index(red, green, box.Low.Blue), box.High.Blue - box.Low.Blue + 1);
                foreach (var bin in run)
                {
                    total = new(total.Count + bin.Count, total.Red + bin.Red, total.Green + bin.Green, total.Blue + bin.Blue);
                }
            }
        }

        return total;
    }
}
