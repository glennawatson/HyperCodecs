// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Selects logical channels and parameters for rendering JPX CIELab.</summary>
/// <param name="Lightness">The logical channel containing L* codes.</param>
/// <param name="A">The logical channel containing a* codes.</param>
/// <param name="B">The logical channel containing b* codes.</param>
/// <param name="Parameters">The selected colour declaration's parameters, or null for the JPX defaults.</param>
[DebuggerDisplay("CIELab channels {Lightness}, {A}, {B}")]
public readonly record struct Jpeg2000CieLabLayout(int Lightness, int A, int B, Jpeg2000CieLabParameters? Parameters)
{
    /// <summary>Gets an optional positive XYZ white for a colour-temperature or custom illuminant.</summary>
    public IccXyz? ReferenceWhite { get; init; }
}
