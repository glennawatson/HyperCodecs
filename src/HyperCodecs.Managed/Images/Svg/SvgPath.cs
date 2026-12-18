// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>Reads SVG path commands into open and closed contours.</summary>
internal static class SvgPath
{
    /// <summary>Reads absolute and relative commands from SVG 1.1 section 8.3 path data.</summary>
    /// <param name="data">The d attribute.</param>
    /// <param name="cancellationToken">Cancels path parsing.</param>
    /// <returns>The completed contours in drawing order.</returns>
    /// <exception cref="InvalidDataException">The path contains invalid commands or operands.</exception>
    internal static List<SvgContour> Read(ReadOnlySpan<char> data, CancellationToken cancellationToken)
    {
        var numbers = new SvgNumbers(data);
        var state = new SvgPathState();
        var command = ' ';
        var initial = true;
        while (!numbers.Finished)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (numbers.AtCommand)
            {
                command = numbers.Command();
            }

            if (initial && command is not ('M' or 'm'))
            {
                throw new InvalidDataException("SVG path must start with a move command.");
            }

            command = ReadCommand(ref numbers, state, command);
            initial = false;
        }

        state.Finish(false);
        return state.Contours;
    }

    /// <summary>Applies one path segment and returns its implicit repetition command.</summary>
    /// <param name="numbers">The reader positioned at the command's operands.</param>
    /// <param name="state">The current path and preceding control point.</param>
    /// <param name="command">The explicit or repeated command letter.</param>
    /// <returns>The command to repeat if the next token is numeric.</returns>
    /// <exception cref="InvalidDataException">The command is not recognized.</exception>
    private static char ReadCommand(ref SvgNumbers numbers, SvgPathState state, char command)
    {
        var upper = char.ToUpperInvariant(command);
        var origin = upper == command ? Vector2.Zero : state.Current;
        switch (upper)
        {
            case 'M':
            {
                state.Move(numbers.Point() + origin);
                return command == upper ? 'L' : 'l';
            }

            case 'Z':
            {
                state.Close();
                return ' ';
            }

            case 'L' or 'H' or 'V':
            {
                state.Line(ReadLine(ref numbers, state.Current, origin, upper));
                break;
            }

            case 'C' or 'S':
            {
                ReadCubic(ref numbers, state, origin, upper);
                break;
            }

            case 'Q' or 'T':
            {
                ReadQuadratic(ref numbers, state, origin, upper);
                break;
            }

            case 'A':
            {
                ReadArc(ref numbers, state, origin);
                break;
            }

            default:
            {
                throw new InvalidDataException("Invalid SVG path command.");
            }
        }

        state.Previous = upper;
        return command;
    }

    /// <summary>Reads a full point or a horizontal or vertical endpoint.</summary>
    /// <param name="numbers">The line operands.</param>
    /// <param name="current">The line's starting point.</param>
    /// <param name="origin">The offset for relative operands.</param>
    /// <param name="command">The uppercase line command.</param>
    /// <returns>The endpoint in user coordinates.</returns>
    private static Vector2 ReadLine(ref SvgNumbers numbers, Vector2 current, Vector2 origin, char command) => command switch
    {
        'H' => new(numbers.Read() + origin.X, current.Y),
        'V' => new(current.X, numbers.Read() + origin.Y),
        _ => numbers.Point() + origin,
    };

    /// <summary>Reads a cubic curve with the smooth control point rule in SVG 1.1 section 8.3.6.</summary>
    /// <param name="numbers">The cubic curve operands.</param>
    /// <param name="state">The active subpath and preceding control point.</param>
    /// <param name="origin">The offset for relative operands.</param>
    /// <param name="command">The uppercase cubic command.</param>
    private static void ReadCubic(ref SvgNumbers numbers, SvgPathState state, Vector2 origin, char command)
    {
        var first = command == 'C' ? numbers.Point() + origin : state.Reflect('C', 'S');
        var second = numbers.Point() + origin;
        var end = numbers.Point() + origin;
        SvgCurves.Cubic(state.StartSegment(), state.Current, first, second, end);
        state.SetCurveEnd(end, second);
    }

    /// <summary>Reads a quadratic curve with the smooth control point rule in SVG 1.1 section 8.3.7.</summary>
    /// <param name="numbers">The quadratic curve operands.</param>
    /// <param name="state">The active subpath and preceding control point.</param>
    /// <param name="origin">The offset for relative operands.</param>
    /// <param name="command">The uppercase quadratic command.</param>
    private static void ReadQuadratic(ref SvgNumbers numbers, SvgPathState state, Vector2 origin, char command)
    {
        var control = command == 'Q' ? numbers.Point() + origin : state.Reflect('Q', 'T');
        var end = numbers.Point() + origin;
        SvgCurves.Quadratic(state.StartSegment(), state.Current, control, end);
        state.SetCurveEnd(end, control);
    }

    /// <summary>Reads an elliptical arc in SVG's endpoint form.</summary>
    /// <param name="numbers">The arc operands.</param>
    /// <param name="state">The active subpath and current point.</param>
    /// <param name="origin">The offset for relative endpoints.</param>
    private static void ReadArc(ref SvgNumbers numbers, SvgPathState state, Vector2 origin)
    {
        var radii = numbers.Point();
        var rotation = numbers.Read();
        var large = numbers.Flag();
        var sweep = numbers.Flag();
        var end = numbers.Point() + origin;
        SvgCurves.Arc(state.StartSegment(), new(state.Current, end, radii, rotation, large, sweep));
        state.SetCurveEnd(end, end);
    }
}
