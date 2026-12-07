// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The floating-point tile quantization conventions from section 4.</summary>
internal enum FitsQuantizationMode
{
    /// <summary>No explicit algorithm was declared.</summary>
    Unspecified = 0,

    /// <summary>The primary tiles contain the original floating-point bits.</summary>
    Lossless = 1,

    /// <summary>The integer grid does not use dithering.</summary>
    NoDither = 2,

    /// <summary>The grid uses subtractive dithering.</summary>
    Subtractive = 3,

    /// <summary>The grid uses subtractive dithering with an exact zero sentinel.</summary>
    PreserveZero = 4,

    /// <summary>The declared method is not supported.</summary>
    Unknown = 5,
}
