// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Ktx;

/// <summary>Lossless storage schemes supported by the KTX 2 reader.</summary>
internal enum KtxSupercompression
{
    /// <summary>Directly stored texels or blocks.</summary>
    None = 0,

    /// <summary>Zstandard per RFC 8878.</summary>
    Zstandard = 2,

    /// <summary>Zlib per RFC 1950.</summary>
    Zlib = 3,
}
