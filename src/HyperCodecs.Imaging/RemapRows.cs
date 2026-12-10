// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Maps rows of premultiplied pixels to a palette, with or without spreading the error.</summary>
internal static class RemapRows
{
    /// <summary>The bits in a channel.</summary>
    private const int ChannelBits = 8;

    /// <summary>The lane holding blue in an error entry.</summary>
    private const int BlueLane = 2;

    /// <summary>The Floyd-Steinberg sixteenths passed ahead along the row.</summary>
    private const int Ahead = 7;

    /// <summary>The Floyd-Steinberg sixteenths passed below and behind.</summary>
    private const int BelowBehind = 3;

    /// <summary>The shift that divides by sixteen.</summary>
    private const int SixteenthShift = 4;

    /// <summary>The fraction bits of an error value: errors are kept in 1/256ths of a channel step.</summary>
    private const int FractionBits = 8;

    /// <summary>Half a channel step in error units, for rounding.</summary>
    private const int HalfStep = 1 << (FractionBits - 1);

    /// <summary>The side of the ordered threshold pattern.</summary>
    private const int PatternSide = 4;

    /// <summary>The thresholds in the ordered pattern.</summary>
    private const float PatternSize = PatternSide * PatternSide;

    /// <summary>Half, to centre the ordered thresholds on zero.</summary>
    private const float Half = 0.5F;

    /// <summary>Gets the 4 by 4 Bayer threshold pattern, row by row.</summary>
    private static ReadOnlySpan<byte> Pattern => [0x00, 0x08, 0x02, 0x0A, 0x0C, 0x04, 0x0E, 0x06, 0x03, 0x0B, 0x01, 0x09, 0x0F, 0x07, 0x0D, 0x05];

    /// <summary>Maps one row with no dither, or with the ordered pattern.</summary>
    /// <param name="row">The row's pixels.</param>
    /// <param name="y">The row number, for the pattern.</param>
    /// <param name="search">The palette search.</param>
    /// <param name="settings">How the row is mapped.</param>
    internal static void Plain(Span<byte> row, int y, in PaletteSearch search, in RemapSettings settings)
    {
        // The pattern's four nudges for this row, rounded to whole channel values once rather than for every pixel.
        var patternRow = Pattern.Slice((y % PatternSide) * PatternSide, PatternSide);
        Span<int> nudges = stackalloc int[PatternSide];
        for (var column = 0; column < PatternSide; column++)
        {
            nudges[column] = (int)MathF.Round(settings.Spread * ((patternRow[column] / PatternSize) - Half + (Half / PatternSize)));
        }

        for (var x = 0; x < row.Length / FramePixel.Bytes; x++)
        {
            var pixel = row.Slice(x * FramePixel.Bytes, FramePixel.Bytes);
            var alpha = pixel[FramePixel.AlphaIndex];
            if (alpha < PaletteHistogram.OpaqueFrom && settings.HasClear)
            {
                // A whole-word store; clearing a four-byte span would call the runtime's general memory clear for every pixel.
                BinaryPrimitives.WriteUInt32LittleEndian(pixel, 0);
                continue;
            }

            var color = PaletteHistogram.Straight(pixel, Math.Max((int)alpha, 1));
            var nudge = nudges[x & (PatternSide - 1)];
            BinaryPrimitives.WriteUInt32LittleEndian(pixel, search.Nearest(Nudge(color.Red, nudge), Nudge(color.Green, nudge), Nudge(color.Blue, nudge)));
        }
    }

    /// <summary>Maps one pixel to the palette and passes its error to the four Floyd-Steinberg neighbours.</summary>
    /// <param name="row">The pixel's row.</param>
    /// <param name="x">The pixel's column.</param>
    /// <param name="step">One column onward in the row's direction: 1 or -1.</param>
    /// <param name="errors">The row's incoming errors and the next row's, one entry per pixel with one of margin at each end.</param>
    /// <param name="search">The palette search.</param>
    /// <param name="hasClear">Whether pixels less than half opaque become clear.</param>
    /// <remarks>The pixel's incoming entry is zeroed as it is read, so a finished row's entries are ready for reuse.</remarks>
    internal static void Diffuse(Span<byte> row, int x, int step, in RemapErrors errors, in PaletteSearch search, bool hasClear)
    {
        var current = errors.Current;
        var next = errors.Next;
        var at = x + 1;
        var incoming = current[at];
        current[at] = Vector128<int>.Zero;
        var pixel = row.Slice(x * FramePixel.Bytes, FramePixel.Bytes);
        var alpha = pixel[FramePixel.AlphaIndex];
        if (alpha < PaletteHistogram.OpaqueFrom && hasClear)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(pixel, 0);
            return;
        }

        var color = PaletteHistogram.Straight(pixel, Math.Max((int)alpha, 1));

        // The error passed on is from the clamped colour. Past the palette's darkest or brightest colour the raw error would grow
        // with every pixel and never be paid back.
        var wanted = Vector128.Clamp((Vector128.Create(color.Red, color.Green, color.Blue, 0) << FractionBits) + incoming, Vector128<int>.Zero, Vector128.Create(byte.MaxValue << FractionBits));
        var rounded = (wanted + Vector128.Create(HalfStep)) >> FractionBits;
        var chosen = search.Nearest(rounded.GetElement(0), rounded.GetElement(1), rounded.GetElement(BlueLane));
        BinaryPrimitives.WriteUInt32LittleEndian(pixel, chosen);
        var error = wanted - (Vector128.Create((int)(byte)chosen, (byte)(chosen >> ChannelBits), (byte)(chosen >> (ChannelBits + ChannelBits)), 0) << FractionBits);

        // Fixed point keeps the arithmetic exact; floats here decay towards zero in dark channels and hit slow denormal arithmetic.
        // The straight-below share takes the remainder, so the four shares add up to the whole error.
        var ahead = (error * Ahead) >> SixteenthShift;
        var behind = (error * BelowBehind) >> SixteenthShift;
        var belowAhead = error >> SixteenthShift;
        current[at + step] += ahead;
        next[at - step] += behind;
        next[at] += error - ahead - behind - belowAhead;
        next[at + step] += belowAhead;
    }

    /// <summary>Nudges a channel value and keeps it in range.</summary>
    /// <param name="value">The value.</param>
    /// <param name="nudge">The nudge.</param>
    /// <returns>The value, 0 to 255.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Nudge(int value, int nudge) => Math.Clamp(value + nudge, 0, byte.MaxValue);
}
