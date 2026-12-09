// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Images.Eps;

/// <summary>Applies PostScript paint and coordinate operators to the active graphics state.</summary>
internal static class EpsGraphics
{
    /// <summary>The maximum supported depth of gsave nesting.</summary>
    private const int MaximumSavedFrames = 64;

    /// <summary>Pushes a copy of the current graphics state, including its path.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <exception cref="NotSupportedException">The graphics stack exceeds the supported depth.</exception>
    internal static void Save(scoped ref EpsDrawingState state)
    {
        var saved = state.GetSaveStack();
        if (saved.Count == MaximumSavedFrames)
        {
            throw new NotSupportedException("The EPS graphics state stack exceeded its supported size.");
        }

        saved.Push(new(state.Pen, state.Path?.Copy()));
    }

    /// <summary>Restores graphics state without erasing any paint added since gsave.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <exception cref="InvalidDataException">The restore has no matching save.</exception>
    internal static void Restore(scoped ref EpsDrawingState state)
    {
        if (state.SavedFrames is not { } saved || !saved.TryPop(out var frame))
        {
            throw new InvalidDataException("PostScript grestore has no matching gsave.");
        }

        state.Pen = frame.Pen;
        state.Path = frame.Path;
    }

    /// <summary>Updates all three paint components from a gray value.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="gray">The gray component, where 1 is white.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void SetGray(scoped ref EpsDrawingState state, float gray) => SetRedGreenBlue(ref state, gray, gray, gray);

    /// <summary>Updates the paint colour using clamped RGB components.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="red">The red component.</param>
    /// <param name="green">The green component.</param>
    /// <param name="blue">The blue component.</param>
    internal static void SetRedGreenBlue(scoped ref EpsDrawingState state, float red, float green, float blue)
    {
        const int GreenShift = 8;
        const int RedShift = 16;
        state.Pen = state.Pen with { Color = (RedGreenBlueByte(red) << RedShift) | (RedGreenBlueByte(green) << GreenShift) | RedGreenBlueByte(blue) };
    }

    /// <summary>Sets the thickness of the stroke in the current coordinate system.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="width">The new line width.</param>
    internal static void SetWidth(scoped ref EpsDrawingState state, float width) =>
        state.Pen = state.Pen with { Width = MathF.Abs(width) };

    /// <summary>Sets the maximum ratio of miter length to stroke width.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="limit">The new miter limit.</param>
    /// <exception cref="InvalidDataException">The limit is less than one.</exception>
    internal static void SetMiterLimit(scoped ref EpsDrawingState state, float limit)
    {
        if (limit < 1)
        {
            throw new InvalidDataException("PostScript setmiterlimit requires a value of at least one.");
        }

        state.Pen = state.Pen with { MiterLimit = limit };
    }

    /// <summary>Chooses one of the three PostScript line cap styles.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="style">The PostScript style number.</param>
    /// <exception cref="InvalidDataException">The line cap style is not defined.</exception>
    internal static void SetLineCap(scoped ref EpsDrawingState state, float style)
    {
        const int Square = 2;
        state.Pen = state.Pen with
        {
            LineCap = style switch
            {
                0 => SvgLineCap.Butt,
                1 => SvgLineCap.Round,
                Square => SvgLineCap.Square,
                _ => throw new InvalidDataException("Invalid PostScript line cap style."),
            },
        };
    }

    /// <summary>Chooses one of the three PostScript line join styles.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="style">The PostScript style number.</param>
    /// <exception cref="InvalidDataException">The line join style is not defined.</exception>
    internal static void SetLineJoin(scoped ref EpsDrawingState state, float style)
    {
        const int Bevel = 2;
        state.Pen = state.Pen with
        {
            LineJoin = style switch
            {
                0 => SvgLineJoin.Miter,
                1 => SvgLineJoin.Round,
                Bevel => SvgLineJoin.Bevel,
                _ => throw new InvalidDataException("Invalid PostScript line join style."),
            },
        };
    }

    /// <summary>Prepends a transform before new user coordinates are constructed.</summary>
    /// <param name="state">The active graphics state.</param>
    /// <param name="additional">The map to prepend.</param>
    /// <exception cref="NotSupportedException">The document changes coordinates during an active path.</exception>
    internal static void Transform(scoped ref EpsDrawingState state, Matrix3x2 additional)
    {
        if (state.Path is not null)
        {
            throw new NotSupportedException("Changing EPS coordinates during an active path is not supported.");
        }

        state.Pen = state.Pen with { Transform = additional * state.Pen.Transform };
    }

    /// <summary>Converts one clamped PostScript colour component to an eight-bit channel.</summary>
    /// <param name="value">The user colour component.</param>
    /// <returns>The nearest eight-bit sample.</returns>
    private static uint RedGreenBlueByte(float value) => (uint)MathF.Round(Math.Clamp(value, 0, 1) * byte.MaxValue);
}
