// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Emf;

/// <summary>Reads drawing operands and maps them through the active device context.</summary>
internal static class EmfShapes
{
    /// <summary>The byte offset of the first drawing operand.</summary>
    private const int Data = EmfRecord.PrefixLength;

    /// <summary>The byte offset of the point count following the record's bounds.</summary>
    private const int PointCountOffset = Data + EmfRectangle.ByteCount;

    /// <summary>The byte offset of the first point in a counted array.</summary>
    private const int PointArrayOffset = PointCountOffset + sizeof(uint);

    /// <summary>The storage required for a PointL structure.</summary>
    private const int WidePointLength = sizeof(long);

    /// <summary>The storage required for a PointS structure.</summary>
    private const int CompactPointLength = sizeof(int);

    /// <summary>The maximum number of polygon vertices reserved on the stack.</summary>
    private const int StackPoints = 64;

    /// <summary>The number of samples along one quarter of an ellipse.</summary>
    private const int ArcSamples = 16;

    /// <summary>The number of ellipse quadrants.</summary>
    private const int Quadrants = 4;

    /// <summary>The angle covered by one quadrant.</summary>
    private const double QuarterTurn = Math.Tau / Quadrants;

    /// <summary>The multiplier for a radius derived from its diameter.</summary>
    private const double Half = 0.5;

    /// <summary>Draws a rectangle, ellipse, or rounded rectangle.</summary>
    /// <param name="command">The box primitive type.</param>
    /// <param name="record">The drawing record.</param>
    /// <param name="surface">The caller's output.</param>
    /// <param name="state">The active device context.</param>
    /// <param name="origin">The recording origin in device coordinates.</param>
    internal static void PaintBox(EmfCommand command, ReadOnlySpan<byte> record, EmfSurface surface, in EmfDrawingState state, EmfPoint origin)
    {
        var bounds = EmfRectangle.Read(record[Data..]);
        if (command == EmfCommand.Rectangle)
        {
            PaintRectangle(bounds, surface, state, origin);
            return;
        }

        var width = Math.Abs((double)bounds.Right - bounds.Left);
        var height = Math.Abs((double)bounds.Bottom - bounds.Top);
        var diameter = command == EmfCommand.Ellipse
            ? new EmfPoint(width, height)
            : ReadPoint(record[(Data + EmfRectangle.ByteCount)..], compact: false);
        var radius = new EmfPoint(Math.Clamp(diameter.X, 0, width) * Half, Math.Clamp(diameter.Y, 0, height) * Half);
        PaintRoundedBox(bounds, radius, surface, state, origin);
    }

    /// <summary>Draws a recorded polygon or sequence of line segments.</summary>
    /// <param name="command">The point array encoding and drawing operation.</param>
    /// <param name="record">The drawing record.</param>
    /// <param name="surface">The caller's output.</param>
    /// <param name="state">The active device context.</param>
    /// <param name="origin">The recording origin in device coordinates.</param>
    /// <param name="token">Cancels point parsing and rendering.</param>
    /// <returns>The current device context after the command.</returns>
    internal static EmfDrawingState PaintPoints(
        EmfCommand command,
        ReadOnlySpan<byte> record,
        EmfSurface surface,
        in EmfDrawingState state,
        EmfPoint origin,
        CancellationToken token)
    {
        var (count, compact, closed, movesCurrent) = DescribePoints(command, record);
        var prior = movesCurrent ? 1 : 0;
        var length = count + prior;
        var rented = length > StackPoints ? ArrayPool<EmfPoint>.Shared.Rent(length) : null;
        scoped Span<EmfPoint> points = rented is null ? stackalloc EmfPoint[StackPoints] : rented;
        try
        {
            if (movesCurrent)
            {
                points[0] = state.Map.Map(state.Position, origin);
            }

            var last = ReadPoints(record[PointArrayOffset..], compact, points[prior..length], state.Map, origin, token);
            PaintContour(points[..length], closed, surface, state);
            return movesCurrent ? state with { Position = last } : state;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<EmfPoint>.Shared.Return(rented);
            }
        }
    }

    /// <summary>Applies a point, current-position change, or line command.</summary>
    /// <param name="command">The point operation.</param>
    /// <param name="record">The drawing record.</param>
    /// <param name="surface">The caller's output.</param>
    /// <param name="state">The active device context.</param>
    /// <param name="origin">The recording origin in device coordinates.</param>
    /// <returns>The current device context after the command.</returns>
    internal static EmfDrawingState PaintPoint(EmfCommand command, ReadOnlySpan<byte> record, EmfSurface surface, in EmfDrawingState state, EmfPoint origin)
    {
        var point = ReadPoint(record[Data..], compact: false);
        if (command == EmfCommand.SetPixel)
        {
            surface.SetPixel(state.Map.Map(point, origin), state.Clip, EmfRecord.UInt32(record, Data + WidePointLength));
            return state;
        }

        if (command == EmfCommand.LineTo)
        {
            surface.Line(state.Map.Map(state.Position, origin), state.Map.Map(point, origin), state);
        }

        return state with { Position = point };
    }

    /// <summary>Reads one signed compact or normal point.</summary>
    /// <param name="source">The bytes starting at the point.</param>
    /// <param name="compact">Whether each coordinate uses sixteen bits.</param>
    /// <returns>The recorded point.</returns>
    internal static EmfPoint ReadPoint(ReadOnlySpan<byte> source, bool compact) =>
        compact
            ? new(EmfRecord.Int16(source, 0), EmfRecord.Int16(source, sizeof(short)))
            : new(EmfRecord.Int32(source, 0), EmfRecord.Int32(source, sizeof(int)));

    /// <summary>Determines which shape a point array draws and checks that its points fit the record.</summary>
    /// <param name="command">The selected point array command.</param>
    /// <param name="record">The bounded record.</param>
    /// <returns>The validated wire layout and drawing mode.</returns>
    /// <exception cref="InvalidDataException">The record's point array is empty or truncated.</exception>
    private static EmfPointLayout DescribePoints(EmfCommand command, ReadOnlySpan<byte> record)
    {
        var compact = command is EmfCommand.Polygon16 or EmfCommand.Polyline16 or EmfCommand.PolylineTo16;
        var closed = command is EmfCommand.Polygon or EmfCommand.Polygon16;
        var movesCurrent = command is EmfCommand.PolylineTo or EmfCommand.PolylineTo16;
        var stride = compact ? CompactPointLength : WidePointLength;
        var count = EmfRecord.UInt32(record, PointCountOffset);
        if (count == 0 || count > (record.Length - PointArrayOffset) / stride)
        {
            throw new InvalidDataException("Invalid enhanced metafile point count.");
        }

        return new((int)count, compact, closed, movesCurrent);
    }

    /// <summary>Maps the recorded points to device space.</summary>
    /// <param name="source">The encoded point bytes.</param>
    /// <param name="compact">Whether the points use sixteen-bit coordinates.</param>
    /// <param name="output">The exact number of device-space vertices to write.</param>
    /// <param name="map">The current mapping.</param>
    /// <param name="origin">The recording origin in device coordinates.</param>
    /// <param name="token">Cancels reading the point array.</param>
    /// <returns>The final point before mapping.</returns>
    private static EmfPoint ReadPoints(ReadOnlySpan<byte> source, bool compact, Span<EmfPoint> output, in EmfMapping map, EmfPoint origin, CancellationToken token)
    {
        var stride = compact ? CompactPointLength : WidePointLength;
        EmfPoint point = default;
        for (var i = 0; i < output.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            point = ReadPoint(source[(i * stride)..], compact);
            output[i] = map.Map(point, origin);
        }

        return point;
    }

    /// <summary>Draws the transformed quadrilateral from a logical rectangle.</summary>
    /// <param name="bounds">The logical rectangle.</param>
    /// <param name="surface">The caller's output.</param>
    /// <param name="state">The active device context.</param>
    /// <param name="origin">The recording origin in device coordinates.</param>
    private static void PaintRectangle(EmfRectangle bounds, EmfSurface surface, in EmfDrawingState state, EmfPoint origin)
    {
        var (left, top, right, bottom) = bounds;
        var map = state.Map;
        Span<EmfPoint> points =
        [
            map.Map(new(left, top), origin),
            map.Map(new(right, top), origin),
            map.Map(new(right, bottom), origin),
            map.Map(new(left, bottom), origin),
        ];
        PaintContour(points, closed: true, surface, state);
    }

    /// <summary>Builds four rounded corners; elliptical boxes use coincident arc centres.</summary>
    /// <param name="bounds">The logical rectangle.</param>
    /// <param name="radius">The corner radii.</param>
    /// <param name="surface">The caller's output.</param>
    /// <param name="state">The active device context.</param>
    /// <param name="origin">The recording origin in device coordinates.</param>
    private static void PaintRoundedBox(EmfRectangle bounds, EmfPoint radius, EmfSurface surface, in EmfDrawingState state, EmfPoint origin)
    {
        var left = Math.Min(bounds.Left, bounds.Right);
        var right = Math.Max(bounds.Left, bounds.Right);
        var top = Math.Min(bounds.Top, bounds.Bottom);
        var bottom = Math.Max(bounds.Top, bounds.Bottom);
        Span<EmfPoint> centers =
        [
            new(right - radius.X, bottom - radius.Y),
            new(left + radius.X, bottom - radius.Y),
            new(left + radius.X, top + radius.Y),
            new(right - radius.X, top + radius.Y),
        ];
        const int PointsPerArc = ArcSamples + 1;
        Span<EmfPoint> points = stackalloc EmfPoint[Quadrants * PointsPerArc];
        for (var quadrant = 0; quadrant < centers.Length; quadrant++)
        {
            WriteArc(points.Slice(quadrant * PointsPerArc, PointsPerArc), centers[quadrant], radius, quadrant * QuarterTurn, state.Map, origin);
        }

        PaintContour(points, closed: true, surface, state);
    }

    /// <summary>Writes one transformed quarter ellipse.</summary>
    /// <param name="points">The exact arc span, including both endpoints.</param>
    /// <param name="center">The ellipse centre.</param>
    /// <param name="radius">The ellipse radii.</param>
    /// <param name="startAngle">The starting angle in radians.</param>
    /// <param name="map">The device mapping.</param>
    /// <param name="origin">The recording origin in device coordinates.</param>
    private static void WriteArc(Span<EmfPoint> points, EmfPoint center, EmfPoint radius, double startAngle, in EmfMapping map, EmfPoint origin)
    {
        const double Step = QuarterTurn / ArcSamples;
        for (var index = 0; index < points.Length; index++)
        {
            var (sine, cosine) = Math.SinCos(startAngle + (index * Step));
            points[index] = map.Map(new(center.X + (radius.X * cosine), center.Y + (radius.Y * sine)), origin);
        }
    }

    /// <summary>Paints a contour using the current pen and the brush for a closed figure.</summary>
    /// <param name="points">The visible contour vertices.</param>
    /// <param name="closed">Whether to close and fill the contour.</param>
    /// <param name="surface">The caller's output.</param>
    /// <param name="state">The active device context.</param>
    private static void PaintContour(ReadOnlySpan<EmfPoint> points, bool closed, EmfSurface surface, in EmfDrawingState state)
    {
        if (closed)
        {
            surface.Fill(points, state.Clip, state.Brush.Color, state.Winding);
        }

        surface.Stroke(points, state, closed);
    }

    /// <summary>The validated size and playback mode of a counted point array.</summary>
    /// <param name="Count">The number of encoded points.</param>
    /// <param name="Compact">Whether the coordinates use 16 bits.</param>
    /// <param name="Closed">Whether the contour is closed and filled.</param>
    /// <param name="MovesCurrent">Whether to connect to and move the current drawing position.</param>
    private readonly record struct EmfPointLayout(int Count, bool Compact, bool Closed, bool MovesCurrent);
}
