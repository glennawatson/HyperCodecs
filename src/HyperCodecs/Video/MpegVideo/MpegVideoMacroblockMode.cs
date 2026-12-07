// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Features enabled by a macroblock type code.</summary>
[Flags]
internal enum MpegVideoMacroblockMode
{
    /// <summary>No flags set.</summary>
    None = 0,

    /// <summary>The macroblock transmits a quantizer scale.</summary>
    Quantizer = 1 << 0,

    /// <summary>The macroblock transmits a forward motion vector.</summary>
    Forward = 1 << 1,

    /// <summary>The macroblock transmits a backward motion vector.</summary>
    Backward = 1 << 2,

    /// <summary>The macroblock transmits a coded block pattern.</summary>
    Pattern = 1 << 3,

    /// <summary>The macroblock transmits previously unpredicted blocks.</summary>
    Intra = 1 << 4,
}
