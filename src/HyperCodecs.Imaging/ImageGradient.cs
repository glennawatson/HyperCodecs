// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperCodecs.Imaging;

/// <summary>
/// A smooth run of colours along a line, outward from a centre or around it. Colours between stops are blended in premultiplied
/// form, as CSS Images Level 3 specifies, so a fade to a clear stop does not darken. The colours are worked out once into a table of
/// <see cref="TableLength"/> premultiplied pixels (4 KB, which stays in the first-level cache while a row is painted), so a gradient
/// is made once and painted many times. It never changes once made.
/// </summary>
[DebuggerDisplay("ImageGradient {Kind} {Spread} from {Origin}")]
public sealed class ImageGradient
{
    /// <summary>The entries in the colour table, for code in this assembly that needs a constant.</summary>
    internal const int TableEntries = 1024;

    /// <summary>The colour table.</summary>
    private readonly uint[] _table;

    /// <summary>Initializes a new instance of the <see cref="ImageGradient"/> class.</summary>
    /// <param name="kind">The shape.</param>
    /// <param name="geometry">The points and size.</param>
    /// <param name="spread">What shows beyond the ends.</param>
    /// <param name="table">The colour table.</param>
    /// <exception cref="ArgumentException">A point or size is not finite.</exception>
    private ImageGradient(ImageGradientKind kind, in GradientGeometry geometry, ImageGradientSpread spread, uint[] table)
    {
        // Every position must be finite, since a position becomes an unchecked index into the table.
        if (!float.IsFinite(geometry.Origin.X + geometry.Origin.Y + geometry.Toward.X + geometry.Toward.Y))
        {
            throw new ArgumentException("The gradient's points must be finite.", nameof(geometry));
        }

        Kind = kind;
        Origin = geometry.Origin;
        Toward = geometry.Toward;
        Spread = spread;
        _table = table;
    }

    /// <summary>Gets the number of entries in every gradient's colour table.</summary>
    public static int TableLength => TableEntries;

    /// <summary>Gets the shape.</summary>
    public ImageGradientKind Kind { get; }

    /// <summary>Gets the start point of a linear gradient, or the centre of a radial or conic one.</summary>
    public Vector2 Origin { get; }

    /// <summary>Gets the end point of a linear gradient; for a radial one, the radius in X; for a conic one, the start angle in radians in X.</summary>
    public Vector2 Toward { get; }

    /// <summary>Gets what shows beyond the ends.</summary>
    public ImageGradientSpread Spread { get; }

    /// <summary>Gets the premultiplied colour table, from the start of the gradient to its end.</summary>
    public ReadOnlySpan<uint> Table => _table;

    /// <summary>Makes a gradient along a line.</summary>
    /// <param name="start">Where the first stop lies, in pixel coordinates.</param>
    /// <param name="end">Where the last stop lies.</param>
    /// <param name="stops">The colours, in order of offset.</param>
    /// <param name="spread">What shows beyond the ends.</param>
    /// <returns>The gradient.</returns>
    /// <exception cref="ArgumentException">There are no stops, an offset is not finite, or the offsets go backward.</exception>
    public static ImageGradient Linear(Vector2 start, Vector2 end, ReadOnlySpan<ImageGradientStop> stops, ImageGradientSpread spread) =>
        new(ImageGradientKind.Linear, new(start, end), CheckSpread(spread), GradientTable.Build(stops));

    /// <summary>Makes a gradient outward from a centre.</summary>
    /// <param name="centre">Where the first stop lies.</param>
    /// <param name="radius">How far out the last stop lies.</param>
    /// <param name="stops">The colours, in order of offset.</param>
    /// <param name="spread">What shows beyond the ends.</param>
    /// <returns>The gradient.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The radius is not positive and finite.</exception>
    /// <exception cref="ArgumentException">There are no stops, an offset is not finite, or the offsets go backward.</exception>
    public static ImageGradient Radial(Vector2 centre, float radius, ReadOnlySpan<ImageGradientStop> stops, ImageGradientSpread spread)
    {
        if (!float.IsFinite(radius) || radius <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), radius, "The radius must be positive and finite.");
        }

        return new(ImageGradientKind.Radial, new(centre, new(radius, 0)), CheckSpread(spread), GradientTable.Build(stops));
    }

    /// <summary>Makes a gradient around a centre, clockwise on screen.</summary>
    /// <param name="centre">The centre.</param>
    /// <param name="startDegrees">Where the first stop lies, in degrees clockwise from pointing right.</param>
    /// <param name="stops">The colours, in order of offset around the full turn.</param>
    /// <returns>The gradient.</returns>
    /// <exception cref="ArgumentException">There are no stops, an offset is not finite, or the offsets go backward.</exception>
    public static ImageGradient Conic(Vector2 centre, float startDegrees, ReadOnlySpan<ImageGradientStop> stops) =>
        new(ImageGradientKind.Conic, new(centre, new(float.DegreesToRadians(startDegrees), 0)), ImageGradientSpread.Repeat, GradientTable.Build(stops));

    /// <summary>Throws unless a spread is known.</summary>
    /// <param name="spread">The spread.</param>
    /// <returns>The same spread, once checked.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The spread is not known.</exception>
    private static ImageGradientSpread CheckSpread(ImageGradientSpread spread) =>
        (uint)spread <= (uint)ImageGradientSpread.Reflect ? spread : throw new ArgumentOutOfRangeException(nameof(spread), spread, "The spread is not known.");
}
