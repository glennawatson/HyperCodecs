// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The exact BITPIX representation of samples stored in a FITS array.</summary>
public enum FitsSampleType
{
    /// <summary>IEEE binary64.</summary>
    Double = -64,

    /// <summary>IEEE binary32.</summary>
    Single = -32,

    /// <summary>No recognized FITS sample type.</summary>
    None = 0,

    /// <summary>Unsigned 8-bit integers.</summary>
    UnsignedByte = 8,

    /// <summary>Signed 16-bit integers.</summary>
    Int16 = 16,

    /// <summary>Signed 32-bit integers.</summary>
    Int32 = 32,

    /// <summary>Signed 64-bit integers.</summary>
    Int64 = 64,
}
