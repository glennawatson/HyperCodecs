// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.EmfPlus;

/// <summary>The solid color and compositing rule for one fill.</summary>
/// <param name="RedGreenBlueAlpha">The logical little-endian RGBA value.</param>
/// <param name="SourceCopy">Whether to replace rather than blend existing pixels.</param>
/// <param name="Ellipse">Whether the shape is the ellipse inside the rectangle.</param>
internal readonly record struct EmfPlusPaint(uint RedGreenBlueAlpha, bool SourceCopy, bool Ellipse)
{
    /// <summary>Gets a value indicating whether this paint leaves the output unchanged.</summary>
    internal bool IsTransparent => !SourceCopy && RedGreenBlueAlpha >> EmfPlusColor.AlphaShift == 0;

    /// <summary>Gets a value indicating whether a rectangle can be written with one color.</summary>
    internal bool CanWriteSolid => !Ellipse && (SourceCopy || RedGreenBlueAlpha >> EmfPlusColor.AlphaShift == byte.MaxValue);

    /// <summary>Returns the native-endian RGBA color to write at a covered pixel.</summary>
    /// <param name="destination">The current native-endian RGBA pixel.</param>
    /// <returns>The replacement pixel.</returns>
    internal uint Apply(uint destination)
    {
        var result = SourceCopy || RedGreenBlueAlpha >> EmfPlusColor.AlphaShift == byte.MaxValue
            ? RedGreenBlueAlpha
            : EmfPlusColor.Over(RedGreenBlueAlpha, EmfPlusColor.ToOtherByteOrder(destination));
        return EmfPlusColor.ToOtherByteOrder(result);
    }
}
