// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies the colour specification payload (T.800 Table I.9, T.801 Table M.22 and T.814 Table D.1).</summary>
public enum Jpeg2000ColorMethod
{
    /// <summary>No colour specification is selected.</summary>
    None = 0,

    /// <summary>A registered colour space identifier with optional space-specific parameters.</summary>
    Enumerated = 1,

    /// <summary>An ICC profile limited to the JP2 input and display profile subset.</summary>
    RestrictedIcc = 2,

    /// <summary>An unrestricted ICC input profile in JPX or JPH.</summary>
    AnyIcc = 3,

    /// <summary>A vendor UUID and vendor-specific colour data in JPX.</summary>
    Vendor = 4,

    /// <summary>ITU-T H.273 colour primaries, transfer characteristics and matrix coefficients in JPH.</summary>
    Parameterized = 5,
}
