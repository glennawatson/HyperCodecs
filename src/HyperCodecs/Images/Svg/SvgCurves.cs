// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>Flattens SVG Bézier segments and elliptical arcs into polygon edges.</summary>
internal static class SvgCurves
{
    /// <summary>Number of edges used to approximate a Bézier.</summary>
    private const int CurveSegments = 24;

    /// <summary>Number of edges used for a full ellipse.</summary>
    private const float ArcSegments = 64;

    /// <summary>Half the difference or sum of the endpoints.</summary>
    private const float Half = 0.5F;

    /// <summary>Appends points along a cubic Bézier segment.</summary>
    /// <param name="points">The subpath receiving the samples.</param>
    /// <param name="start">The segment's starting point.</param>
    /// <param name="first">The control point nearest the start.</param>
    /// <param name="second">The control point nearest the end.</param>
    /// <param name="end">The segment's endpoint.</param>
    internal static void Cubic(List<Vector2> points, Vector2 start, Vector2 first, Vector2 second, Vector2 end)
    {
        for (var i = 1; i < CurveSegments; i++)
        {
            var fraction = (float)i / CurveSegments;
            var startToFirst = Vector2.Lerp(start, first, fraction);
            var firstToSecond = Vector2.Lerp(first, second, fraction);
            var secondToEnd = Vector2.Lerp(second, end, fraction);
            points.Add(Vector2.Lerp(Vector2.Lerp(startToFirst, firstToSecond, fraction), Vector2.Lerp(firstToSecond, secondToEnd, fraction), fraction));
        }

        points.Add(end);
    }

    /// <summary>Appends points along a quadratic Bézier segment.</summary>
    /// <param name="points">The subpath receiving the samples.</param>
    /// <param name="start">The segment's starting point.</param>
    /// <param name="control">The quadratic control point.</param>
    /// <param name="end">The segment's endpoint.</param>
    internal static void Quadratic(List<Vector2> points, Vector2 start, Vector2 control, Vector2 end)
    {
        for (var i = 1; i < CurveSegments; i++)
        {
            var fraction = (float)i / CurveSegments;
            points.Add(Vector2.Lerp(Vector2.Lerp(start, control, fraction), Vector2.Lerp(control, end, fraction), fraction));
        }

        points.Add(end);
    }

    /// <summary>Converts an SVG endpoint arc to centre form and appends its samples.</summary>
    /// <param name="points">The subpath receiving the arc.</param>
    /// <param name="arc">The two endpoints, ellipse and direction flags.</param>
    internal static void Arc(List<Vector2> points, in SvgArc arc)
    {
        if (arc.Start == arc.End)
        {
            return;
        }

        var radii = Vector2.Abs(arc.Radii);
        if (radii.X == 0 || radii.Y == 0)
        {
            points.Add(arc.End);
            return;
        }

        var rotation = Matrix3x2.CreateRotation(SvgTransforms.Radians(arc.Rotation));
        var inverse = new Matrix3x2(rotation.M11, rotation.M21, rotation.M12, rotation.M22, 0, 0);
        var halfSpan = Vector2.TransformNormal((arc.Start - arc.End) * Half, inverse);
        var radial = halfSpan / radii;
        var distance = radial.Length();
        if (!float.IsFinite(distance) || distance == 0)
        {
            points.Add(arc.End);
            return;
        }

        if (distance > 1)
        {
            radii *= distance;
            radial /= distance;
        }

        AppendArc(points, arc, rotation, radii, radial);
    }

    /// <summary>Samples the corrected ellipse in the specified sweep direction.</summary>
    /// <param name="points">The subpath receiving the transformed samples.</param>
    /// <param name="arc">The source arc endpoints and flags.</param>
    /// <param name="rotation">The ellipse's rotation.</param>
    /// <param name="radii">The corrected radii.</param>
    /// <param name="radial">The normalized half-span of the chord.</param>
    private static void AppendArc(List<Vector2> points, in SvgArc arc, Matrix3x2 rotation, Vector2 radii, Vector2 radial)
    {
        var lengthSquared = radial.LengthSquared();
        var coefficient = MathF.CopySign(MathF.Sqrt(MathF.Max(0, (1 - lengthSquared) / lengthSquared)), arc.Large == arc.Sweep ? -1 : 1);
        var centerInEllipse = new Vector2(radial.Y, -radial.X) * coefficient;
        var center = Vector2.TransformNormal(centerInEllipse * radii, rotation) + ((arc.Start + arc.End) * Half);
        var start = radial - centerInEllipse;
        var finish = -radial - centerInEllipse;
        var angle = MathF.Atan2(start.Y, start.X);
        var sweep = MathF.Atan2(finish.Y, finish.X) - angle;
        sweep = AdjustSweep(sweep, arc.Sweep);
        var steps = (int)MathF.Ceiling(ArcSegments * MathF.Abs(sweep) / MathF.Tau);
        for (var i = 1; i < steps; i++)
        {
            var sample = angle + (sweep * i / steps);
            var local = new Vector2(MathF.Cos(sample), MathF.Sin(sample)) * radii;
            points.Add(Vector2.TransformNormal(local, rotation) + center);
        }

        points.Add(arc.End);
    }

    /// <summary>Selects the signed sweep which follows the arc's direction flag.</summary>
    /// <param name="sweep">The difference between the endpoint angles.</param>
    /// <param name="forward">Whether to sweep toward increasing angles.</param>
    /// <returns>The directed angle in radians.</returns>
    private static float AdjustSweep(float sweep, bool forward)
    {
        if (forward && sweep < 0)
        {
            return sweep + MathF.Tau;
        }

        return !forward && sweep > 0 ? sweep - MathF.Tau : sweep;
    }
}
