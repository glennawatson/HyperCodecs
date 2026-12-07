// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Images.Eps;

/// <summary>Owns the bounded working state for one managed EPS drawing.</summary>
/// <param name="viewport">Maps default PostScript points to raster coordinates.</param>
/// <param name="surface">The destination raster and cancellation token.</param>
internal ref struct EpsDrawingState(Matrix3x2 viewport, SvgSurface surface)
{
    /// <summary>The lazily allocated graphics stack.</summary>
    private Stack<EpsDrawFrame>? _savedFrames;

    /// <summary>Gets the raster viewport transform.</summary>
    internal readonly Matrix3x2 Viewport { get; } = viewport;

    /// <summary>Gets the caller's raster.</summary>
    internal readonly SvgSurface Surface { get; } = surface;

    /// <summary>Gets or sets the active geometry, if any.</summary>
    internal SvgPathState? Path { get; set; }

    /// <summary>Gets the saved graphics states, if any.</summary>
    internal readonly Stack<EpsDrawFrame>? SavedFrames => _savedFrames;

    /// <summary>Gets or sets the paint and affine state.</summary>
    internal EpsPen Pen { get; set; } = EpsPen.Default;

    /// <summary>Gets or sets the budget passed to the shared solid-colour rasterizer.</summary>
    internal SvgSceneContext RasterState { get; set; }

    /// <summary>Gets or creates this drawing's stack of saved states.</summary>
    /// <returns>The active graphics stack.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Stack<EpsDrawFrame> GetSaveStack() => _savedFrames ??= new();
}
