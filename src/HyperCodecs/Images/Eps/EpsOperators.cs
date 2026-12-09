// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Eps;

/// <summary>The allowlist of PostScript drawing operators interpreted by the EPS renderer.</summary>
internal static class EpsOperators
{
    /// <summary>Dispatches an ASCII operator directly from the encoded token.</summary>
    /// <param name="command">The nonempty candidate operator.</param>
    /// <param name="state">The active graphics state.</param>
    /// <param name="operands">The numeric operand stack.</param>
    /// <exception cref="NotSupportedException">The operation is outside the drawing subset.</exception>
    internal static void Run(scoped ReadOnlySpan<byte> command, scoped ref EpsDrawingState state, scoped ref EpsOperands operands)
    {
        var operation = Find(command)
            ?? throw new NotSupportedException("The EPS document uses a drawing operator outside the managed subset.");
        operation(ref state, ref operands);
    }

    /// <summary>Routes tokens by their leading byte and matches the complete operator name.</summary>
    /// <param name="command">The nonempty operator token.</param>
    /// <returns>The recognized operation, or null.</returns>
    private static EpsOperator? Find(ReadOnlySpan<byte> command) =>
        command[0] switch
        {
            (byte)'c' or (byte)'l' or (byte)'m' or (byte)'n' => FindPath(command),
            (byte)'e' when command.SequenceEqual("eofill"u8) => static (scoped ref state, scoped ref _) => EpsPathDrawing.PaintPath(ref state, stroke: false, evenOdd: true),
            (byte)'f' when command.SequenceEqual("fill"u8) => static (scoped ref state, scoped ref _) => EpsPathDrawing.PaintPath(ref state, stroke: false, evenOdd: false),
            (byte)'g' when command.SequenceEqual("gsave"u8) => static (scoped ref state, scoped ref _) => EpsGraphics.Save(ref state),
            (byte)'g' when command.SequenceEqual("grestore"u8) => static (scoped ref state, scoped ref _) => EpsGraphics.Restore(ref state),
            (byte)'r' => FindRelative(command),
            (byte)'s' => FindStyle(command),
            (byte)'t' when command.SequenceEqual("translate"u8) => static (scoped ref state, scoped ref operands) =>
                EpsGraphics.Transform(ref state, Matrix3x2.CreateTranslation(operands.PopPoint())),
            _ => null,
        };

    /// <summary>Matches absolute path commands.</summary>
    /// <param name="command">The operator token.</param>
    /// <returns>The recognized operation, or null.</returns>
    private static EpsOperator? FindPath(ReadOnlySpan<byte> command) =>
        command switch
        {
            _ when command.SequenceEqual("closepath"u8) => static (scoped ref state, scoped ref _) => state.Path?.Close(),
            _ when command.SequenceEqual("curveto"u8) => static (scoped ref state, scoped ref operands) => Curve(ref state, ref operands, relative: false),
            _ when command.SequenceEqual("lineto"u8) => static (scoped ref state, scoped ref operands) => EpsPathDrawing.Line(ref state, operands.PopPoint()),
            _ when command.SequenceEqual("moveto"u8) => static (scoped ref state, scoped ref operands) => EpsPathDrawing.Move(ref state, operands.PopPoint()),
            _ when command.SequenceEqual("newpath"u8) => static (scoped ref state, scoped ref _) => state.Path = null,
            _ => null,
        };

    /// <summary>Matches relative path, rectangle and rotation commands.</summary>
    /// <param name="command">The operator token.</param>
    /// <returns>The recognized operation, or null.</returns>
    private static EpsOperator? FindRelative(ReadOnlySpan<byte> command) =>
        command switch
        {
            _ when command.SequenceEqual("rmoveto"u8) => static (scoped ref state, scoped ref operands) =>
                EpsPathDrawing.Move(ref state, EpsPathDrawing.CurrentPoint(ref state) + operands.PopPoint()),
            _ when command.SequenceEqual("rlineto"u8) => static (scoped ref state, scoped ref operands) =>
                EpsPathDrawing.Line(ref state, EpsPathDrawing.CurrentPoint(ref state) + operands.PopPoint()),
            _ when command.SequenceEqual("rcurveto"u8) => static (scoped ref state, scoped ref operands) => Curve(ref state, ref operands, relative: true),
            _ when command.SequenceEqual("rectfill"u8) => static (scoped ref state, scoped ref operands) => Rectangle(ref state, ref operands, stroke: false),
            _ when command.SequenceEqual("rectstroke"u8) => static (scoped ref state, scoped ref operands) => Rectangle(ref state, ref operands, stroke: true),
            _ when command.SequenceEqual("rotate"u8) => Rotate,
            _ => null,
        };

    /// <summary>Matches style operations and the remaining commands beginning with s.</summary>
    /// <param name="command">The operator token.</param>
    /// <returns>The recognized operation, or null.</returns>
    private static EpsOperator? FindStyle(ReadOnlySpan<byte> command) =>
        command switch
        {
            _ when command.SequenceEqual("stroke"u8) => static (scoped ref state, scoped ref _) => EpsPathDrawing.PaintPath(ref state, stroke: true, evenOdd: false),
            _ when command.SequenceEqual("scale"u8) => static (scoped ref state, scoped ref operands) =>
                EpsGraphics.Transform(ref state, Matrix3x2.CreateScale(operands.PopPoint())),
            _ when command.SequenceEqual("showpage"u8) => static (scoped ref _, scoped ref _) => { },
            _ when command.StartsWith("set"u8) => FindSetter(command),
            _ => null,
        };

    /// <summary>Matches paint and stroke parameter names.</summary>
    /// <param name="command">The operator token.</param>
    /// <returns>The recognized operation, or null.</returns>
    private static EpsOperator? FindSetter(ReadOnlySpan<byte> command) =>
        command switch
        {
            _ when command.SequenceEqual("setgray"u8) => static (scoped ref state, scoped ref operands) => EpsGraphics.SetGray(ref state, operands.Pop()),
            _ when command.SequenceEqual("setrgbcolor"u8) => SetRedGreenBlue,
            _ when command.SequenceEqual("setlinewidth"u8) => static (scoped ref state, scoped ref operands) => EpsGraphics.SetWidth(ref state, operands.Pop()),
            _ when command.SequenceEqual("setlinecap"u8) => static (scoped ref state, scoped ref operands) => EpsGraphics.SetLineCap(ref state, operands.Pop()),
            _ when command.SequenceEqual("setlinejoin"u8) => static (scoped ref state, scoped ref operands) => EpsGraphics.SetLineJoin(ref state, operands.Pop()),
            _ when command.SequenceEqual("setmiterlimit"u8) => static (scoped ref state, scoped ref operands) => EpsGraphics.SetMiterLimit(ref state, operands.Pop()),
            _ => null,
        };

    /// <summary>Adds a cubic curve with absolute or relative control points.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="operands">The numeric operand stack.</param>
    /// <param name="relative">Whether the points are relative to the current point.</param>
    private static void Curve(scoped ref EpsDrawingState state, scoped ref EpsOperands operands, bool relative)
    {
        var origin = relative ? EpsPathDrawing.CurrentPoint(ref state) : Vector2.Zero;
        var end = operands.PopPoint() + origin;
        var second = operands.PopPoint() + origin;
        var first = operands.PopPoint() + origin;
        EpsPathDrawing.Curve(ref state, first, second, end);
    }

    /// <summary>Fills or strokes a rectangular area.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="operands">The numeric operand stack.</param>
    /// <param name="stroke">Whether to stroke instead of fill.</param>
    private static void Rectangle(scoped ref EpsDrawingState state, scoped ref EpsOperands operands, bool stroke)
    {
        var extent = operands.PopPoint();
        EpsPathDrawing.Rectangle(ref state, operands.PopPoint(), extent, stroke);
    }

    /// <summary>Applies RGB paint in PostScript operand order.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="operands">The numeric operand stack.</param>
    private static void SetRedGreenBlue(scoped ref EpsDrawingState state, scoped ref EpsOperands operands)
    {
        var blue = operands.Pop();
        var green = operands.Pop();
        EpsGraphics.SetRedGreenBlue(ref state, operands.Pop(), green, blue);
    }

    /// <summary>Converts a PostScript counter-clockwise angle to the matrix's units.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="operands">The numeric operand stack.</param>
    private static void Rotate(scoped ref EpsDrawingState state, scoped ref EpsOperands operands)
    {
        const float HalfTurnDegrees = 180;
        EpsGraphics.Transform(ref state, Matrix3x2.CreateRotation(operands.Pop() * (MathF.PI / HalfTurnDegrees)));
    }
}
