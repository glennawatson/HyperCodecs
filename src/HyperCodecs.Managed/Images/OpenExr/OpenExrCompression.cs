// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.OpenExr;

/// <summary>The supported OpenEXR compression methods and the header's missing-value marker.</summary>
internal enum OpenExrCompression
{
    /// <summary>The header does not declare a method.</summary>
    Missing = -1,

    /// <summary>Raw scanlines or tiles.</summary>
    None = 0,

    /// <summary>Byte prediction followed by run-length encoding.</summary>
    RunLength = 1,

    /// <summary>One scanline per zlib chunk.</summary>
    Zips = 2,

    /// <summary>Up to sixteen scanlines per zlib chunk.</summary>
    Zip = 3,
}
