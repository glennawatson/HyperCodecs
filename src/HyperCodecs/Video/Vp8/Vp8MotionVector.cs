// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp8;

/// <summary>A signed displacement in eighths of a luma pixel.</summary>
/// <param name="X">The horizontal displacement.</param>
/// <param name="Y">The vertical displacement.</param>
internal readonly record struct Vp8MotionVector(int X, int Y)
{
    /// <summary>The number of bits used for subpixel precision.</summary>
    internal const int FractionBits = 3;

    /// <summary>The number of subpixel steps in one luma sample.</summary>
    internal const int FractionScale = 1 << FractionBits;

    /// <summary>The mask for the fractional portion of a motion component.</summary>
    internal const int FractionMask = FractionScale - 1;

    /// <summary>Adds a decoded differential to the prediction base.</summary>
    /// <param name="delta">The signed motion differential.</param>
    /// <returns>The vector with the differential added.</returns>
    internal Vp8MotionVector Add(Vp8MotionVector delta) => new(X + delta.X, Y + delta.Y);

    /// <summary>Applies the opposite reference-frame sign convention.</summary>
    /// <returns>The vector with each direction reversed.</returns>
    internal Vp8MotionVector Negate() => new(-X, -Y);
}
