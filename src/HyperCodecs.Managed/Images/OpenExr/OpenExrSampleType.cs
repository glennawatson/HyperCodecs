// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.OpenExr;

/// <summary>The channel sample representations in the OpenEXR file format.</summary>
internal enum OpenExrSampleType
{
    /// <summary>An unsigned 32-bit integer.</summary>
    UInt = 0,

    /// <summary>A 16-bit floating-point number.</summary>
    Half = 1,

    /// <summary>A 32-bit floating-point number.</summary>
    Float = 2,
}
