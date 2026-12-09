// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.TiffFax;

/// <summary>Classic TIFF field types used by the black-and-white fax profiles.</summary>
internal enum TiffFaxField
{
    /// <summary>An unsigned byte, including the fax profile number.</summary>
    Byte = 1,

    /// <summary>An unsigned sixteen-bit value.</summary>
    Short = 3,

    /// <summary>An unsigned thirty-two-bit value.</summary>
    Long = 4,

    /// <summary>A numerator and denominator stored as unsigned thirty-two-bit values.</summary>
    Rational = 5,

    /// <summary>A thirty-two-bit offset to a TIFF image file directory.</summary>
    ImageFileDirectory = 13,
}
