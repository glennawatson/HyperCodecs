// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Works out a run of a gradient's colours along one row. A row's positions are set up in double precision, then worked out eight
/// pixels at a time in single precision, rebased every <see cref="BlockPixels"/> pixels so the single-precision sums stay small
/// enough to pick the right table entry however far the row lies from the gradient.
/// </summary>
internal static class GradientRows
{
    /// <summary>Half a pixel, for pixel centres and rounding.</summary>
    private const float Half = 0.5F;

    /// <summary>The reflect spread's period.</summary>
    private const float ReflectPeriod = 2;

    /// <summary>The largest table index.</summary>
    private const float LastEntry = ImageGradient.TableEntries - 1;

    /// <summary>The pixels worked out from one double-precision start, which keeps a block's positions within a few periods.</summary>
    private const int BlockPixels = 256;

    /// <summary>The largest radial position worked out in single precision, where a position's rounding is under half an entry.</summary>
    private const double SinglePrecisionReach = 4096;

    /// <summary>Writes the colours of a run of pixels.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="y">The row.</param>
    /// <param name="x">The first column.</param>
    /// <param name="colors">The premultiplied pixel words written, one per pixel.</param>
    internal static void Write(ImageGradient gradient, int y, int x, Span<uint> colors)
    {
        switch (gradient.Kind)
        {
            case ImageGradientKind.Linear:
            {
                Linear(gradient, y, x, colors);
                break;
            }

            case ImageGradientKind.Radial:
            {
                Radial(gradient, y, x, colors);
                break;
            }

            default:
            {
                Conic(gradient, y, x, colors);
                break;
            }
        }
    }

    /// <summary>Writes a run of a linear gradient.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="y">The row.</param>
    /// <param name="x">The first column.</param>
    /// <param name="colors">The colours.</param>
    private static void Linear(ImageGradient gradient, int y, int x, Span<uint> colors)
    {
        double alongX = gradient.Toward.X - gradient.Origin.X;
        double alongY = gradient.Toward.Y - gradient.Origin.Y;
        var length = (alongX * alongX) + (alongY * alongY);

        // A gradient with no length has no direction, so every pixel takes the first stop.
        if (length <= 0)
        {
            colors.Fill(gradient.Table[0]);
            return;
        }

        var step = alongX / length;
        var first = (((x + Half - (double)gradient.Origin.X) * alongX) + ((y + Half - (double)gradient.Origin.Y) * alongY)) / length;
        if (gradient.Spread == ImageGradientSpread.Pad)
        {
            Padded(gradient, first, step, colors);
            return;
        }

        Run(gradient, first, step, colors);
    }

    /// <summary>
    /// Writes a padded linear run: pixels before the gradient take the first entry and pixels past it the last, as solid runs, and
    /// only the pixels within it are looked up, from a start rebased to the first of them.
    /// </summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="first">The first pixel's position.</param>
    /// <param name="step">The change in position per pixel.</param>
    /// <param name="colors">The colours.</param>
    private static void Padded(ImageGradient gradient, double first, double step, Span<uint> colors)
    {
        var table = gradient.Table;
        if (step == 0)
        {
            colors.Fill(table[Entry(Math.Clamp(first, 0, 1), ImageGradientSpread.Pad)]);
            return;
        }

        // Each pixel's side of the gradient's ends, from solving first + i * step = 0 and = 1 in double precision.
        var atStart = Crossing(first, step, 0, colors.Length);
        var atEnd = Crossing(first, step, 1, colors.Length);
        var inside = Math.Min(atStart, atEnd);
        var outside = Math.Max(atStart, atEnd);
        colors[..inside].Fill(step > 0 ? table[0] : table[^1]);
        colors[outside..].Fill(step > 0 ? table[^1] : table[0]);
        Run(gradient, first + (inside * step), step, colors[inside..outside]);
    }

    /// <summary>Counts the pixels of a run that lie before a position is reached.</summary>
    /// <param name="first">The first pixel's position.</param>
    /// <param name="step">The change in position per pixel, not zero.</param>
    /// <param name="position">The position.</param>
    /// <param name="count">The pixels in the run.</param>
    /// <returns>The pixels, from 0 to <paramref name="count"/>.</returns>
    private static int Crossing(double first, double step, double position, int count)
    {
        var at = Math.Ceiling((position - first) / step);
        return (int)Math.Clamp(at, 0, count);
    }

    /// <summary>Writes a run whose position grows by the same step each pixel, in blocks rebased in double precision.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="first">The first pixel's position.</param>
    /// <param name="step">The change in position per pixel.</param>
    /// <param name="colors">The colours.</param>
    private static void Run(ImageGradient gradient, double first, double step, Span<uint> colors)
    {
        var period = Period(gradient.Spread);

        // A padded run's step can pass single precision's range; capping it keeps the first pixel's zero times step finite.
        var single = float.Clamp((float)Reduce(step, period), float.MinValue, float.MaxValue);
        for (var start = 0; start < colors.Length; start += BlockPixels)
        {
            var block = colors.Slice(start, Math.Min(BlockPixels, colors.Length - start));
            Steps(gradient, (float)Reduce(first + (start * step), period), single, block);
        }
    }

    /// <summary>Writes a block whose position grows by the same step each pixel.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="first">The first pixel's position.</param>
    /// <param name="step">The change in position per pixel.</param>
    /// <param name="colors">The colours.</param>
    private static void Steps(ImageGradient gradient, float first, float step, Span<uint> colors)
    {
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var lanes = Vector256<float>.Indices * step;
            for (; index <= colors.Length - Vector256<float>.Count; index += Vector256<float>.Count)
            {
                Look(gradient, Vector256.Create(first + (index * step)) + lanes, colors.Slice(index, Vector256<float>.Count));
            }
        }

        for (; index < colors.Length; index++)
        {
            colors[index] = gradient.Table[Entry(first + (index * step), gradient.Spread)];
        }
    }

    /// <summary>Writes a run of a radial gradient.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="y">The row.</param>
    /// <param name="x">The first column.</param>
    /// <param name="colors">The colours.</param>
    private static void Radial(ImageGradient gradient, int y, int x, Span<uint> colors)
    {
        var inverse = 1 / (double)gradient.Toward.X;
        var down = (y + Half - (double)gradient.Origin.Y) * inverse;
        var across = (x + Half - (double)gradient.Origin.X) * inverse;
        var farthest = Math.Max(Math.Abs(across), Math.Abs(across + (colors.Length * inverse)));

        // Far from the centre, measured in radii, single precision would round a distance by more than a table entry.
        if (Math.Sqrt((farthest * farthest) + (down * down)) >= SinglePrecisionReach)
        {
            for (var index = 0; index < colors.Length; index++)
            {
                var column = across + (index * inverse);
                colors[index] = gradient.Table[Entry(Math.Sqrt((column * column) + (down * down)), gradient.Spread)];
            }

            return;
        }

        Distances(gradient, (float)across, (float)inverse, (float)down, colors);
    }

    /// <summary>Writes a radial run in single precision.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="across">The first pixel's offset across from the centre, in radii.</param>
    /// <param name="step">The change across per pixel, in radii.</param>
    /// <param name="down">The row's offset down from the centre, in radii.</param>
    /// <param name="colors">The colours.</param>
    private static void Distances(ImageGradient gradient, float across, float step, float down, Span<uint> colors)
    {
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var lanes = Vector256<float>.Indices * step;
            var downSquared = Vector256.Create(down * down);
            for (; index <= colors.Length - Vector256<float>.Count; index += Vector256<float>.Count)
            {
                var columns = Vector256.Create(across + (index * step)) + lanes;
                Look(gradient, Vector256.Sqrt(Vector256.FusedMultiplyAdd(columns, columns, downSquared)), colors.Slice(index, Vector256<float>.Count));
            }
        }

        for (; index < colors.Length; index++)
        {
            var column = across + (index * step);
            colors[index] = gradient.Table[Entry(MathF.Sqrt((column * column) + (down * down)), gradient.Spread)];
        }
    }

    /// <summary>Writes a run of a conic gradient.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="y">The row.</param>
    /// <param name="x">The first column.</param>
    /// <param name="colors">The colours.</param>
    private static void Conic(ImageGradient gradient, int y, int x, Span<uint> colors)
    {
        var down = y + Half - gradient.Origin.Y;
        var across = x + Half - gradient.Origin.X;
        var start = gradient.Toward.X / MathF.Tau;
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var rows = Vector256.Create(down);
            var turnStart = Vector256.Create(start);
            ref var table = ref MemoryMarshal.GetReference(gradient.Table);
            for (; index <= colors.Length - Vector256<float>.Count; index += Vector256<float>.Count)
            {
                var turns = (ConicAngles.Atan2(rows, Vector256.Create(across + index) + Vector256<float>.Indices) * Vector256.Create(1 / MathF.Tau)) - turnStart;
                var folded = turns - Vector256.Floor(turns);
                var entries = Vector256.ConvertToInt32(Vector256.FusedMultiplyAdd(folded, Vector256.Create(LastEntry), Vector256.Create(Half)));
                for (var lane = 0; lane < Vector256<int>.Count; lane++)
                {
                    colors[index + lane] = Unsafe.Add(ref table, entries.GetElement(lane));
                }
            }
        }

        for (; index < colors.Length; index++)
        {
            var turns = (MathF.Atan2(down, across + index) / MathF.Tau) - start;
            colors[index] = gradient.Table[Entry(turns, ImageGradientSpread.Repeat)];
        }
    }

    /// <summary>Gets the length after which a spread's colours repeat.</summary>
    /// <param name="spread">The spread.</param>
    /// <returns>The period, or zero for a padded gradient, which never repeats.</returns>
    private static double Period(ImageGradientSpread spread) => spread switch
    {
        ImageGradientSpread.Repeat => 1,
        ImageGradientSpread.Reflect => ReflectPeriod,
        _ => 0,
    };

    /// <summary>Moves a position by whole periods to lie from zero up to one period, which leaves its colour unchanged.</summary>
    /// <param name="position">The position.</param>
    /// <param name="period">The period, or zero to leave the position as it is.</param>
    /// <returns>The reduced position.</returns>
    private static double Reduce(double position, double period) =>
        period <= 0 ? position : position - (Math.Floor(position / period) * period);

    /// <summary>Looks up eight positions.</summary>
    /// <param name="gradient">The gradient.</param>
    /// <param name="positions">The positions along the gradient.</param>
    /// <param name="colors">The eight colours written.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Look(ImageGradient gradient, Vector256<float> positions, Span<uint> colors)
    {
        var spread = gradient.Spread switch
        {
            ImageGradientSpread.Pad => Vector256.Min(Vector256.Max(positions, Vector256<float>.Zero), Vector256<float>.One),
            ImageGradientSpread.Repeat => positions - Vector256.Floor(positions),
            _ => Reflect(positions),
        };
        var entries = Vector256.ConvertToInt32(Vector256.FusedMultiplyAdd(spread, Vector256.Create(LastEntry), Vector256.Create(Half)));
        ref var table = ref MemoryMarshal.GetReference(gradient.Table);
        for (var lane = 0; lane < Vector256<int>.Count; lane++)
        {
            colors[lane] = Unsafe.Add(ref table, entries.GetElement(lane));
        }
    }

    /// <summary>Folds positions into a back-and-forth run from 0 to 1.</summary>
    /// <param name="positions">The positions.</param>
    /// <returns>The folded positions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Reflect(Vector256<float> positions)
    {
        var halves = positions * Vector256.Create(Half);
        var cycle = (halves - Vector256.Floor(halves)) * Vector256.Create(ReflectPeriod);
        return Vector256<float>.One - Vector256.Abs(cycle - Vector256<float>.One);
    }

    /// <summary>Gets the table entry for one position.</summary>
    /// <param name="position">The position along the gradient.</param>
    /// <param name="spread">What shows beyond the ends.</param>
    /// <returns>The entry.</returns>
    private static int Entry(double position, ImageGradientSpread spread)
    {
        var folded = spread switch
        {
            ImageGradientSpread.Pad => Math.Clamp(position, 0, 1),
            ImageGradientSpread.Repeat => position - Math.Floor(position),
            _ => 1 - Math.Abs((((position * Half) - Math.Floor(position * Half)) * ReflectPeriod) - 1),
        };
        return (int)((folded * LastEntry) + Half);
    }
}
