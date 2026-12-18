// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The vector width used to find nonzero coefficients.</summary>
internal enum JpegMaskWidth
{
    /// <summary>Individual comparisons without vectors.</summary>
    Scalar = 0,

    /// <summary>One 128-bit comparison of the first eight coefficients.</summary>
    LowVector128 = 1,

    /// <summary>Eight 128-bit comparisons of the whole block.</summary>
    Vector128 = 2,

    /// <summary>Four 256-bit comparisons of the whole block.</summary>
    Vector256 = 3,

    /// <summary>Two 512-bit comparisons of the whole block.</summary>
    Vector512 = 4,
}
