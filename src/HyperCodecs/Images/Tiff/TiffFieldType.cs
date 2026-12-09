// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The TIFF directory field types and BigTIFF extensions.</summary>
internal enum TiffFieldType
{
    /// <summary>An unsigned byte.</summary>
    Byte = 1,

    /// <summary>A byte of ASCII text.</summary>
    Ascii = 2,

    /// <summary>An unsigned 16-bit value.</summary>
    Short = 3,

    /// <summary>An unsigned 32-bit value.</summary>
    Long = 4,

    /// <summary>A pair of unsigned 32-bit values.</summary>
    Rational = 5,

    /// <summary>A signed byte.</summary>
    SignedByte = 6,

    /// <summary>A byte with tag-specific interpretation.</summary>
    Undefined = 7,

    /// <summary>A signed 16-bit value.</summary>
    SignedShort = 8,

    /// <summary>A signed 32-bit value.</summary>
    SignedLong = 9,

    /// <summary>A pair of signed 32-bit values.</summary>
    SignedRational = 10,

    /// <summary>A binary32 floating-point value.</summary>
    Float = 11,

    /// <summary>A binary64 floating-point value.</summary>
    Double = 12,

    /// <summary>A 32-bit directory pointer.</summary>
    ImageFileDirectory = 13,

    /// <summary>An unsigned 64-bit value.</summary>
    Long8 = 16,

    /// <summary>A signed 64-bit value.</summary>
    SignedLong8 = 17,

    /// <summary>A 64-bit directory pointer.</summary>
    ImageFileDirectory8 = 18,
}
