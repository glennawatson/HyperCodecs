// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Defines the placement of one codestream axis in the target image.</summary>
/// <param name="Origin">The original reference position to which the layer applies its translation.</param>
/// <param name="Denominator">The denominator for scale and translation.</param>
/// <param name="Scale">The scale numerator.</param>
/// <param name="Translation">The translation numerator.</param>
[DebuggerDisplay("{Scale}/{Denominator}, origin {Origin}, translation {Translation}")]
internal readonly record struct Jpeg2000PresentationGridPlacement(long Origin, ushort Denominator, byte Scale, byte Translation)
{
    /// <summary>Combines both registration systems using integer units and rounds nearest with ties toward the lower sample.</summary>
    /// <param name="first">The first index in the component's reduced grid.</param>
    /// <param name="spacing">The component's original SIZ sample separation.</param>
    /// <param name="quantum">The original width of one reduced position.</param>
    /// <param name="offset">The CRG displacement in fractions of the original separation.</param>
    /// <returns>The affine inverse of that component's placement.</returns>
    internal Jpeg2000RegistrationAxis CreateAxis(uint first, int spacing, long quantum, ushort offset)
    {
        const int FixedPoint = Jpeg2000ComponentRegistrationMarker.Denominator;
        var period = spacing * quantum;
        var interval = period * Scale * FixedPoint;
        var sampleOrigin = ((((long)first * period) - Origin) * Scale) + Translation;
        var centre = (sampleOrigin * FixedPoint) + ((long)offset * spacing * Scale);
        return new(((interval - 1) >> 1) - centre, Denominator * quantum * FixedPoint, interval);
    }
}
