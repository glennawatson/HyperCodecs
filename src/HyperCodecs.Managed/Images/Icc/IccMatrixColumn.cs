// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Combines one channel's tone response curve with its profile connection space colorant.</summary>
internal readonly ref struct IccMatrixColumn
{
    /// <summary>Initializes a new instance of the <see cref="IccMatrixColumn"/> struct.</summary>
    /// <param name="curve">The device-to-linear tone response.</param>
    /// <param name="colorant">The XYZ response to a unit linear sample.</param>
    internal IccMatrixColumn(IccToneCurve curve, IccXyz colorant)
    {
        Curve = curve;
        Colorant = colorant;
    }

    /// <summary>Gets the device-to-linear tone response.</summary>
    internal IccToneCurve Curve { get; }

    /// <summary>Gets the XYZ response to a unit linear sample.</summary>
    internal IccXyz Colorant { get; }
}
