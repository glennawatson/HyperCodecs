// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Adapts the named illuminants of T.801 Table M.29 for CIELab display.</summary>
internal static class Jpeg2000LabIlluminants
{
    /// <summary>The code for D50, written as an unsigned big-endian integer.</summary>
    private const uint D50 = 0x0044_3530;

    /// <summary>The code for D65.</summary>
    private const uint D65 = 0x0044_3635;

    /// <summary>The code for D75.</summary>
    private const uint D75 = 0x0044_3735;

    /// <summary>The code for standard illuminant A.</summary>
    private const uint Sa = 0x0000_5341;

    /// <summary>The code for standard illuminant C.</summary>
    private const uint Sc = 0x0000_5343;

    /// <summary>The code for fluorescent illuminant F2.</summary>
    private const uint F2 = 0x0000_4632;

    /// <summary>The code for fluorescent illuminant F7.</summary>
    private const uint F7 = 0x0000_4637;

    /// <summary>The code for fluorescent illuminant F11.</summary>
    private const uint F11 = 0x0046_3131;

    /// <summary>The smallest normalized cone response accepted as a stable divisor.</summary>
    private const double MinimumCone = 1E-12;

    /// <summary>The Bradford transform from XYZ into cone responses.</summary>
    private static readonly IccRedGreenBlueMatrix Bradford = new(new(0.8951, -0.7502, 0.0389), new(0.2664, 1.7135, -0.0685), new(-0.1614, 0.0367, 1.0296));

    /// <summary>The inverse Bradford cone transform.</summary>
    private static readonly IccRedGreenBlueMatrix Inverse = new(new(0.9869929, 0.4323053, -0.0085287), new(-0.1470543, 0.5183603, 0.0400428), new(0.1599627, 0.0492912, 0.9684867));

    /// <summary>The D50 output connection white's cone responses.</summary>
    private static readonly IccXyz Connection = Bradford.MultiplyScalar(IccLookupProfileConnectionSpace.WhiteX, 1, IccLookupProfileConnectionSpace.WhiteZ);

    /// <summary>The default projection to linear sRGB from white-relative D50 XYZ.</summary>
    private static readonly Jpeg2000LabProjection Default = Build(new(0.96422, 1, 0.82521));

    /// <summary>The white-relative projection for T.42 section 6.2.1's D65 white.</summary>
    private static readonly Jpeg2000LabProjection Daylight65 = Build(new(0.95045, 1, 1.08892));

    /// <summary>The white-relative projection for D75 (CIE 015:2018, 1931 observer).</summary>
    private static readonly Jpeg2000LabProjection Daylight75 = Build(FromChromaticity(0.29903, 0.31488));

    /// <summary>The white-relative projection for standard illuminant A (CIE 015:2018, 1931 observer).</summary>
    private static readonly Jpeg2000LabProjection IlluminantA = Build(FromChromaticity(0.44758, 0.40745));

    /// <summary>The white-relative projection for illuminant C (CIE 015:2018, 1931 observer).</summary>
    private static readonly Jpeg2000LabProjection IlluminantC = Build(FromChromaticity(0.31006, 0.31616));

    /// <summary>The white-relative projection for fluorescent F2 (CIE 015:2018, 1931 observer).</summary>
    private static readonly Jpeg2000LabProjection Fluorescent2 = Build(FromChromaticity(0.37210, 0.37530));

    /// <summary>The white-relative projection for fluorescent F7 (CIE 015:2018, 1931 observer).</summary>
    private static readonly Jpeg2000LabProjection Fluorescent7 = Build(FromChromaticity(0.31290, 0.32920));

    /// <summary>The white-relative projection for fluorescent F11 (CIE 015:2018, 1931 observer).</summary>
    private static readonly Jpeg2000LabProjection Fluorescent11 = Build(FromChromaticity(0.38050, 0.37690));

    /// <summary>Gets the projection for the selected illuminant or caller-provided white.</summary>
    /// <param name="layout">The selected JPX CIELab declaration.</param>
    /// <returns>The transform from normalized XYZ to linear sRGB.</returns>
    /// <exception cref="NotSupportedException">No reference white is specified for a colour-temperature or unknown illuminant.</exception>
    internal static Jpeg2000LabProjection Get(in Jpeg2000CieLabLayout layout) => layout.ReferenceWhite is { } white ? Build(white) : (layout.Parameters?.IlluminantCode ?? D50) switch
        {
            D50 => Default,
            D65 => Daylight65,
            D75 => Daylight75,
            Sa => IlluminantA,
            Sc => IlluminantC,
            F2 => Fluorescent2,
            F7 => Fluorescent7,
            F11 => Fluorescent11,
            _ => throw new NotSupportedException("The JPX Lab illuminant requires an explicit XYZ reference white."),
        };

    /// <summary>Builds the combined white-scale, Bradford and sRGB transform once.</summary>
    /// <param name="white">The source white in XYZ.</param>
    /// <returns>The three resulting linear sRGB contributions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The source white is not a valid positive Bradford reference.</exception>
    private static Jpeg2000LabProjection Build(IccXyz white)
    {
        if (!Valid(white.X) || !Valid(white.Y) || !Valid(white.Z))
        {
            throw new ArgumentOutOfRangeException(nameof(white), "The JPX Lab reference white must have positive finite XYZ coordinates.");
        }

        white = new(white.X / white.Y, 1, white.Z / white.Y);
        var cone = Bradford.MultiplyScalar(white.X, white.Y, white.Z);
        if (!ValidCone(cone.X) || !ValidCone(cone.Y) || !ValidCone(cone.Z))
        {
            throw new ArgumentOutOfRangeException(nameof(white), "The JPX Lab white must have positive finite Bradford cone responses.");
        }

        var scale = new IccXyz(Connection.X / cone.X, Connection.Y / cone.Y, Connection.Z / cone.Z);
        return new(
            IccSrgb.Project(Adapt(Bradford.Red, white.X, scale)),
            IccSrgb.Project(Adapt(Bradford.Green, white.Y, scale)),
            IccSrgb.Project(Adapt(Bradford.Blue, white.Z, scale)));
    }

    /// <summary>Checks one tristimulus value before normalizing by Y.</summary>
    /// <param name="value">The supplied colour coordinate.</param>
    /// <returns>Whether the value is positive and finite.</returns>
    private static bool Valid(double value) => double.IsNormal(value) && value > 0;

    /// <summary>Checks a cone response before using it as an adaptation divisor.</summary>
    /// <param name="value">One cone response of the white.</param>
    /// <returns>Whether the response produces a stable positive gain.</returns>
    private static bool ValidCone(double value) => double.IsFinite(value) && value > MinimumCone;

    /// <summary>Adapts one white-relative axis to ICC D50 XYZ.</summary>
    /// <param name="column">The Bradford matrix column for the axis.</param>
    /// <param name="white">The scale from relative to source XYZ on this axis.</param>
    /// <param name="gain">The three Bradford cone gains.</param>
    /// <returns>The corresponding contribution to D50 XYZ.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IccXyz Adapt(IccXyz column, double white, IccXyz gain) =>
        Inverse.MultiplyScalar(column.X * white * gain.X, column.Y * white * gain.Y, column.Z * white * gain.Z);

    /// <summary>Reads a standard illuminant's xy chromaticity as unit-Y tristimulus values.</summary>
    /// <param name="x">The x chromaticity.</param>
    /// <param name="y">The y chromaticity.</param>
    /// <returns>The white in XYZ.</returns>
    private static IccXyz FromChromaticity(double x, double y) => new(x / y, 1, (1 - x - y) / y);
}
