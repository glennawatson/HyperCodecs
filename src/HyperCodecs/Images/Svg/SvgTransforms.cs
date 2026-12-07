// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Xml;

namespace HyperCodecs.Images.Svg;

/// <summary>Parses SVG affine transform lists.</summary>
internal static class SvgTransforms
{
    /// <summary>The rotation in degrees corresponding to half a turn.</summary>
    private const float HalfTurn = 180;

    /// <summary>Reads the affine transform controlling an element or clip-path definition.</summary>
    /// <param name="element">The element supplying the transform property.</param>
    /// <returns>The resulting local transform, or identity when it is absent.</returns>
    internal static Matrix3x2 Local(XmlReader element)
    {
        var transformText = SvgGeometry.Presentation(element, "transform").Trim();
        return transformText.SequenceEqual("none") ? Matrix3x2.Identity : Read(transformText);
    }

    /// <summary>Composes transforms in SVG order, rightmost matrix applied first.</summary>
    /// <param name="source">The transform function list.</param>
    /// <returns>The resulting affine transformation.</returns>
    /// <exception cref="InvalidDataException">The list contains a malformed transform.</exception>
    internal static Matrix3x2 Read(ReadOnlySpan<char> source)
    {
        var result = Matrix3x2.Identity;
        source = source.Trim();
        while (!source.IsEmpty)
        {
            var start = source.IndexOf('(');
            var end = source.IndexOf(')');
            if (start < 0 || end < start)
            {
                throw new InvalidDataException("Invalid SVG transform.");
            }

            var numbers = new SvgNumbers(source[(start + 1)..end]);
            var transform = ReadTransform(source[..start].TrimEnd(), ref numbers);
            if (!numbers.Finished)
            {
                throw new InvalidDataException("Too many arguments in SVG transform.");
            }

            result = transform * result;
            source = source[(end + 1)..].TrimStart();
            if (!source.IsEmpty && source[0] == ',')
            {
                source = source[1..].TrimStart();
            }
        }

        return result;
    }

    /// <summary>Converts degrees to the radians used by matrix and curve operations.</summary>
    /// <param name="degrees">The angle in degrees.</param>
    /// <returns>The same angle in radians.</returns>
    internal static float Radians(float degrees) => degrees * (MathF.PI / HalfTurn);

    /// <summary>Reads one transform function.</summary>
    /// <param name="name">The transform function name.</param>
    /// <param name="numbers">The reader over its arguments.</param>
    /// <returns>The affine transform for this function.</returns>
    /// <exception cref="InvalidDataException">The function name is not recognized.</exception>
    private static Matrix3x2 ReadTransform(ReadOnlySpan<char> name, ref SvgNumbers numbers) => name switch
    {
        "matrix" => new(numbers.Read(), numbers.Read(), numbers.Read(), numbers.Read(), numbers.Read(), numbers.Read()),
        "translate" => Matrix3x2.CreateTranslation(numbers.Read(), numbers.Finished ? 0 : numbers.Read()),
        "scale" => Scale(ref numbers),
        "rotate" => Rotate(ref numbers),
        "skewX" => Matrix3x2.CreateSkew(Radians(numbers.Read()), 0),
        "skewY" => Matrix3x2.CreateSkew(0, Radians(numbers.Read())),
        _ => throw new InvalidDataException("Unknown SVG transform."),
    };

    /// <summary>Reads a common scale or independent X and Y scales.</summary>
    /// <param name="numbers">The scale arguments.</param>
    /// <returns>The axis-aligned scale transform.</returns>
    private static Matrix3x2 Scale(ref SvgNumbers numbers)
    {
        var x = numbers.Read();
        return Matrix3x2.CreateScale(x, numbers.Finished ? x : numbers.Read());
    }

    /// <summary>Reads a rotation about an optional centre.</summary>
    /// <param name="numbers">The angle and optional rotation centre.</param>
    /// <returns>The affine rotation, including any pivot translation.</returns>
    private static Matrix3x2 Rotate(ref SvgNumbers numbers)
    {
        var angle = Radians(numbers.Read());
        return numbers.Finished ? Matrix3x2.CreateRotation(angle) : Matrix3x2.CreateRotation(angle, numbers.Point());
    }
}
