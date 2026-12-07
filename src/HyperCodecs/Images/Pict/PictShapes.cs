// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Pict;

/// <summary>Renders the primitive QuickDraw shape families.</summary>
internal static class PictShapes
{
    /// <summary>The QuickDraw pen mode that replaces pixels with pattern colors.</summary>
    internal const ushort CopyPattern = 8;

    /// <summary>Selects the family from a word-sized opcode.</summary>
    private const int FamilyMask = 0xFFF0;

    /// <summary>Selects the frame, paint, erase, invert or fill verb.</summary>
    private const int VerbMask = 0x07;

    /// <summary>Indicates that the shape reuses the geometry from its family.</summary>
    private const int SameBounds = 0x08;

    /// <summary>The rectangle drawing opcode family.</summary>
    private const int RectangleFamily = 0x30;

    /// <summary>The rounded rectangle drawing opcode family.</summary>
    private const int RoundFamily = 0x40;

    /// <summary>The oval drawing opcode family.</summary>
    private const int OvalFamily = 0x50;

    /// <summary>The region drawing opcode family.</summary>
    private const int RegionFamily = 0x80;

    /// <summary>The width and height of a monochrome QuickDraw pattern.</summary>
    private const int PatternTile = 8;

    /// <summary>Selects a row or column within the repeating pattern.</summary>
    private const int PatternMask = PatternTile - 1;

    /// <summary>The bit containing the pattern's top-left pixel.</summary>
    private const int LastPatternBit = (PatternTile * PatternTile) - 1;

    /// <summary>The number of edges moved when applying an inset to a diameter.</summary>
    private const int DiameterFactor = 2;

    /// <summary>The sample location within one unit square.</summary>
    private const double PixelCenter = 0.5;

    /// <summary>Recognizes an opcode family with supported QuickDraw shape verbs.</summary>
    /// <param name="opcode">The possible drawing operation.</param>
    /// <returns>Whether the opcodes of the family are handled by the shape reader.</returns>
    internal static bool Matches(ushort opcode) => (opcode & FamilyMask) is RectangleFamily or RoundFamily or OvalFamily or RegionFamily;

    /// <summary>Executes a QuickDraw shape or consumes a reserved shape payload.</summary>
    /// <param name="opcode">The selected shape family and drawing verb.</param>
    /// <param name="reader">The reader at the start of the geometry.</param>
    /// <param name="canvas">The graphics state and output.</param>
    internal static void Play(ushort opcode, ref PictReader reader, ref PictCanvas canvas)
    {
        var family = opcode & FamilyMask;
        var shape = (PictShape)(opcode & VerbMask);
        var same = (opcode & SameBounds) != 0;
        if (shape > PictShape.Fill)
        {
            SkipReserved(family, same, ref reader);
            return;
        }

        var rectangle = ReadBounds(family, same, ref reader, ref canvas);
        var curve = family switch
        {
            RoundFamily => canvas.OvalSize,
            OvalFamily => new PictPoint(rectangle.Height, rectangle.Width),
            _ => default,
        };

        Draw(ref canvas, rectangle, curve, shape);
    }

    /// <summary>Skips the geometry of an unused QuickDraw shape verb.</summary>
    /// <param name="family">The shape family.</param>
    /// <param name="same">Whether the opcode omits geometry.</param>
    /// <param name="reader">The reader at the start of the optional payload.</param>
    private static void SkipReserved(int family, bool same, ref PictReader reader)
    {
        if (same)
        {
            return;
        }

        if (family == RegionFamily)
        {
            reader.Skip(reader.ReadWord() - sizeof(ushort));
            return;
        }

        _ = reader.ReadRect();
    }

    /// <summary>Reads shape bounds or reuses the last geometry for that family.</summary>
    /// <param name="family">The shape family.</param>
    /// <param name="same">Whether the opcode reuses the previous bounds.</param>
    /// <param name="reader">The reader at the start of the optional geometry.</param>
    /// <param name="canvas">The stored geometry and drawing state.</param>
    /// <returns>The rectangle enclosing the shape.</returns>
    private static PictRect ReadBounds(int family, bool same, ref PictReader reader, ref PictCanvas canvas)
    {
        switch (family)
        {
            case RectangleFamily:
            {
                canvas.LastRectangle = same ? canvas.LastRectangle : reader.ReadRect();
                return canvas.LastRectangle;
            }

            case RoundFamily:
            {
                canvas.LastRoundedRectangle = same ? canvas.LastRoundedRectangle : reader.ReadRect();
                return canvas.LastRoundedRectangle;
            }

            case OvalFamily:
            {
                canvas.LastOval = same ? canvas.LastOval : reader.ReadRect();
                return canvas.LastOval;
            }

            default:
            {
                canvas.LastRegion = same ? canvas.LastRegion : reader.ReadRectRegion();
                return canvas.LastRegion;
            }
        }
    }

    /// <summary>Rasterizes horizontal spans of a primitive within the clip.</summary>
    /// <param name="canvas">The graphics settings and output pixels.</param>
    /// <param name="bounds">The outer boundary of the primitive.</param>
    /// <param name="curve">The full corner ellipse diameters, or zero for squared corners.</param>
    /// <param name="shape">The drawing verb.</param>
    private static void Draw(ref PictCanvas canvas, PictRect bounds, PictPoint curve, PictShape shape)
    {
        var visible = canvas.Clip.Intersect(bounds);
        if (visible.IsEmpty || (shape == PictShape.Frame && (canvas.PenSize.X <= 0 || canvas.PenSize.Y <= 0)))
        {
            return;
        }

        var pattern = GetPattern(ref canvas, shape);
        curve = new(Math.Min(bounds.Height, curve.Y), Math.Min(bounds.Width, curve.X));
        var outside = new Outline(bounds, curve);
        var inside = GetInnerOutline(bounds, curve, canvas.PenSize, shape);
        for (var y = visible.Top; y < visible.Bottom; y++)
        {
            canvas.CancellationToken.ThrowIfCancellationRequested();
            DrawRow(ref canvas, y, visible, outside, inside, pattern);
        }
    }

    /// <summary>Finds the interior excluded when framing the shape.</summary>
    /// <param name="bounds">The outer boundary of the primitive.</param>
    /// <param name="curve">The full corner ellipse diameters.</param>
    /// <param name="pen">The pen height and width.</param>
    /// <param name="shape">The drawing verb.</param>
    /// <returns>The excluded interior, or empty bounds for other verbs.</returns>
    private static Outline GetInnerOutline(PictRect bounds, PictPoint curve, PictPoint pen, PictShape shape) =>
        shape == PictShape.Frame
            ? new(bounds.Inset(pen.Y, pen.X), new(curve.Y - (DiameterFactor * pen.Y), curve.X - (DiameterFactor * pen.X)))
            : default;

    /// <summary>Selects the graphics state that applies to the drawing verb.</summary>
    /// <param name="canvas">The current pen, background and fill settings.</param>
    /// <param name="shape">The drawing verb.</param>
    /// <returns>The pattern and colors, or an instruction to invert existing pixels.</returns>
    /// <exception cref="NotSupportedException">The frame or paint operation uses a pen mode other than patCopy.</exception>
    private static Pattern GetPattern(ref PictCanvas canvas, PictShape shape)
    {
        var bits = shape switch
        {
            PictShape.Erase => canvas.BackgroundPattern,
            PictShape.Fill => canvas.FillPattern,
            _ => canvas.PenPattern,
        };

        if (shape is PictShape.Frame or PictShape.Paint && canvas.PenMode != CopyPattern)
        {
            throw new NotSupportedException("Only the patCopy QuickDraw pen mode is supported.");
        }

        return new(bits, canvas.Foreground, canvas.Background, shape == PictShape.Invert);
    }

    /// <summary>Draws the visible part of one shape row, excluding any framed interior.</summary>
    /// <param name="canvas">The writable canvas.</param>
    /// <param name="y">The QuickDraw coordinate of the row.</param>
    /// <param name="visible">The clipped bounds of the shape.</param>
    /// <param name="outside">The outer edge of the shape.</param>
    /// <param name="inside">The shape interior to omit when framing.</param>
    /// <param name="pattern">The pattern and colors for the drawing verb.</param>
    private static void DrawRow(ref PictCanvas canvas, int y, PictRect visible, in Outline outside, in Outline inside, in Pattern pattern)
    {
        var row = canvas.GetRow(y);
        var outer = GetRowExtent(outside, y);
        var inner = GetRowExtent(inside, y);
        var left = Math.Max(visible.Left, outer.Left);
        var right = Math.Min(visible.Right, outer.Right);
        if (inner.Left < inner.Right)
        {
            Paint(row, canvas.Frame.Left, y, left, Math.Min(right, inner.Left), pattern);
            left = Math.Max(left, inner.Right);
        }

        Paint(row, canvas.Frame.Left, y, left, right, pattern);
    }

    /// <summary>Finds the columns whose pixel centers lie inside one horizontal slice of the shape.</summary>
    /// <param name="outline">The shape geometry.</param>
    /// <param name="y">The QuickDraw coordinate of the row.</param>
    /// <returns>The horizontal bounds, which can be empty.</returns>
    private static Extent GetRowExtent(in Outline outline, int y)
    {
        var (bounds, curve) = outline;
        if (y < bounds.Top || y >= bounds.Bottom || bounds.IsEmpty)
        {
            return default;
        }

        if (curve.X <= 0 || curve.Y <= 0)
        {
            return new(bounds.Left, bounds.Right);
        }

        var radiusY = curve.Y * PixelCenter;
        var distance = Math.Min(y - bounds.Top, bounds.Bottom - y - 1) + PixelCenter;
        if (distance >= radiusY)
        {
            return new(bounds.Left, bounds.Right);
        }

        var fraction = 1 - (distance / radiusY);
        var inset = (int)Math.Ceiling((curve.X * PixelCenter * (1 - Math.Sqrt(1 - (fraction * fraction)))) - PixelCenter);
        return new(bounds.Left + inset, bounds.Right - inset);
    }

    /// <summary>Writes a clipped span using solid, repeating or invert paint.</summary>
    /// <param name="row">The packed RGBA output row.</param>
    /// <param name="frameLeft">The QuickDraw coordinate of its first column.</param>
    /// <param name="y">The QuickDraw coordinate of the row.</param>
    /// <param name="left">The first covered column.</param>
    /// <param name="right">The first column after the covered span.</param>
    /// <param name="pattern">The pattern and colors for the drawing verb.</param>
    private static void Paint(Span<byte> row, int frameLeft, int y, int left, int right, in Pattern pattern)
    {
        if (left >= right)
        {
            return;
        }

        if (pattern.Invert)
        {
            Invert(row.Slice((left - frameLeft) * ImageSize.PixelBytes, (right - left) * ImageSize.PixelBytes));
            return;
        }

        if (pattern.Bits is 0 or ulong.MaxValue)
        {
            FillSolid(row, frameLeft, left, right, pattern.Bits == 0 ? pattern.Background : pattern.Foreground);
            return;
        }

        var patternRow = (y & PatternMask) * PatternTile;
        for (var x = left; x < right; x++)
        {
            var pixel = row[((x - frameLeft) * ImageSize.PixelBytes)..];
            var color = ((pattern.Bits >> (LastPatternBit - patternRow - (x & PatternMask))) & 1) != 0
                ? pattern.Foreground
                : pattern.Background;
            BinaryPrimitives.WriteUInt32LittleEndian(pixel, color);
        }
    }

    /// <summary>Inverts the RGB samples without changing alpha.</summary>
    /// <param name="row">The clipped span of packed pixels.</param>
    private static void Invert(Span<byte> row)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(row);
        var mask = BitConverter.IsLittleEndian ? PictColor.RgbMask : BinaryPrimitives.ReverseEndianness(PictColor.RgbMask);
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] ^= mask;
        }
    }

    /// <summary>Fills a solid run using the runtime's vectorized span fill and scalar fallback.</summary>
    /// <param name="row">The packed RGBA output row.</param>
    /// <param name="frameLeft">The QuickDraw coordinate of its first column.</param>
    /// <param name="left">The first covered column.</param>
    /// <param name="right">The first column after the covered span.</param>
    /// <param name="color">The color as a little-endian RGBA word.</param>
    private static void FillSolid(Span<byte> row, int frameLeft, int left, int right, uint color)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(row.Slice((left - frameLeft) * ImageSize.PixelBytes, (right - left) * ImageSize.PixelBytes));
        pixels.Fill(BitConverter.IsLittleEndian ? color : BinaryPrimitives.ReverseEndianness(color));
    }

    /// <summary>A rectangle with optional elliptical corners.</summary>
    /// <param name="Bounds">The exterior of the geometry.</param>
    /// <param name="Curve">The diameters of the corner ellipse.</param>
    private readonly record struct Outline(PictRect Bounds, PictPoint Curve);

    /// <summary>The horizontal coverage of one scan line.</summary>
    /// <param name="Left">The first covered pixel.</param>
    /// <param name="Right">The first pixel to the right of the span.</param>
    private readonly record struct Extent(int Left, int Right);

    /// <summary>The pattern selected by a drawing verb.</summary>
    /// <param name="Bits">The repeating QuickDraw pattern.</param>
    /// <param name="Foreground">The color for a set pattern bit.</param>
    /// <param name="Background">The color for a clear pattern bit.</param>
    /// <param name="Invert">Whether to invert existing colors instead of drawing the pattern.</param>
    private readonly record struct Pattern(ulong Bits, uint Foreground, uint Background, bool Invert);
}
