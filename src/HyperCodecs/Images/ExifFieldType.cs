// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Identifies the storage format of an Exif field.</summary>
public enum ExifFieldType
{
    /// <summary>No field is available.</summary>
    None = 0,

    /// <summary>An unsigned byte.</summary>
    Byte = 1,

    /// <summary>A byte of NUL-terminated ASCII text.</summary>
    Ascii = 2,

    /// <summary>An unsigned 16-bit integer.</summary>
    Short = 3,

    /// <summary>An unsigned 32-bit integer.</summary>
    Long = 4,

    /// <summary>A pair of unsigned 32-bit integers, numerator then denominator.</summary>
    Rational = 5,

    /// <summary>A signed byte.</summary>
    SignedByte = 6,

    /// <summary>A byte whose meaning is defined by the tag.</summary>
    Undefined = 7,

    /// <summary>A signed 16-bit integer.</summary>
    SignedShort = 8,

    /// <summary>A signed 32-bit integer.</summary>
    SignedLong = 9,

    /// <summary>A pair of signed 32-bit integers, numerator then denominator.</summary>
    SignedRational = 10,

    /// <summary>A 32-bit IEEE floating-point number.</summary>
    Float = 11,

    /// <summary>A 64-bit IEEE floating-point number.</summary>
    Double = 12,
}
