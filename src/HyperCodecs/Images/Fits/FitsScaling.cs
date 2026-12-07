// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Calibration for physical FITS sample values.</summary>
/// <param name="Scale">The BSCALE multiplier applied to stored values.</param>
/// <param name="Zero">The BZERO offset added after multiplication.</param>
/// <param name="Blank">The optional raw integer value that denotes an undefined sample.</param>
[DebuggerDisplay("Scale {Scale}, zero {Zero}, blank {Blank}")]
public readonly record struct FitsScaling(double Scale, double Zero, long? Blank)
{
    /// <summary>Gets the defaults for omitted FITS calibration cards.</summary>
    public static FitsScaling Identity => new(1, 0, null);
}
