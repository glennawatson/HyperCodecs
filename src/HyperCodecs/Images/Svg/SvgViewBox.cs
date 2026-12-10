// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>A viewport in its parent's user coordinates.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The horizontal extent.</param>
/// <param name="Height">The vertical extent.</param>
internal readonly record struct SvgViewBox(float X, float Y, float Width, float Height)
{
    /// <summary>The midpoint used for centred alignment.</summary>
    private const float Midpoint = 0.5F;

    /// <summary>Reads the user-coordinate frame an element supplies, or the viewport's own size when it supplies none.</summary>
    /// <param name="element">The element that may have a viewBox attribute.</param>
    /// <param name="viewport">The containing viewport.</param>
    /// <returns>The frame used for child coordinates.</returns>
    /// <exception cref="InvalidDataException">The box has invalid values or dimensions.</exception>
    internal static SvgViewBox Read(SvgXmlCursor element, SvgViewBox viewport) =>
        element.TryAttribute("viewBox", out var value) ? Read(value.Span) : new(0, 0, viewport.Width, viewport.Height);

    /// <summary>Reads a user-coordinate frame.</summary>
    /// <param name="value">The viewBox attribute.</param>
    /// <returns>The frame used for child coordinates.</returns>
    /// <exception cref="InvalidDataException">The box has invalid values or dimensions.</exception>
    internal static SvgViewBox Read(ReadOnlySpan<char> value)
    {
        var values = new SvgNumbers(value);
        var box = new SvgViewBox(values.Read(), values.Read(), values.Read(), values.Read());
        if (!values.Finished || box.Width < 0 || box.Height < 0)
        {
            throw new InvalidDataException("Invalid SVG viewBox dimensions.");
        }

        return box;
    }

    /// <summary>Maps this view box into the viewport using the requested aspect ratio.</summary>
    /// <param name="viewport">The destination rectangle.</param>
    /// <param name="aspectRatio">The optional preserveAspectRatio value.</param>
    /// <returns>The affine map from this view box to the viewport.</returns>
    internal Matrix3x2 Map(SvgViewBox viewport, ReadOnlySpan<char> aspectRatio)
    {
        var scaleX = viewport.Width / Width;
        var scaleY = viewport.Height / Height;
        var options = aspectRatio.Trim();
        var align = ReadWord(ref options);
        if (align.SequenceEqual("defer"))
        {
            align = ReadWord(ref options);
        }

        if (align.SequenceEqual("none"))
        {
            return Matrix(viewport, scaleX, scaleY, 0, 0);
        }

        var scale = options.SequenceEqual("slice") ? MathF.Max(scaleX, scaleY) : MathF.Min(scaleX, scaleY);
        return Matrix(viewport, scale, scale, Alignment(align, "xMin", "xMax"), Alignment(align, "YMin", "YMax"));
    }

    /// <summary>Finds the space preceding the content along one axis.</summary>
    /// <param name="text">The alignment keyword for both axes.</param>
    /// <param name="near">The near-edge keyword.</param>
    /// <param name="far">The far-edge keyword.</param>
    /// <returns>The fraction of space before the aligned view box.</returns>
    private static float Alignment(ReadOnlySpan<char> text, ReadOnlySpan<char> near, ReadOnlySpan<char> far)
    {
        if (text.Contains(near, StringComparison.Ordinal))
        {
            return 0;
        }

        return text.Contains(far, StringComparison.Ordinal) ? 1 : Midpoint;
    }

    /// <summary>Reads one whitespace-separated option.</summary>
    /// <param name="text">The remaining alignment text.</param>
    /// <returns>The next option, or an empty span.</returns>
    private static ReadOnlySpan<char> ReadWord(scoped ref ReadOnlySpan<char> text)
    {
        var end = text.IndexOfAny(" \r\n\t");
        if (end < 0)
        {
            var word = text;
            text = [];
            return word;
        }

        var result = text[..end];
        text = text[end..].TrimStart();
        return result;
    }

    /// <summary>Composes the viewport origin, alignment, scale and view box origin.</summary>
    /// <param name="viewport">The destination rectangle.</param>
    /// <param name="horizontalScale">The horizontal scale.</param>
    /// <param name="verticalScale">The vertical scale.</param>
    /// <param name="horizontalAlignment">The fraction of horizontal free space before the view box.</param>
    /// <param name="verticalAlignment">The fraction of vertical free space before the view box.</param>
    /// <returns>The aligned affine map.</returns>
    private Matrix3x2 Matrix(SvgViewBox viewport, float horizontalScale, float verticalScale, float horizontalAlignment, float verticalAlignment)
    {
        var x = viewport.X + (horizontalAlignment * (viewport.Width - (Width * horizontalScale))) - (X * horizontalScale);
        var y = viewport.Y + (verticalAlignment * (viewport.Height - (Height * verticalScale))) - (Y * verticalScale);
        return new(horizontalScale, 0, 0, verticalScale, x, y);
    }
}
