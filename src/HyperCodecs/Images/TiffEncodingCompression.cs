// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Selects the lossless compression of TIFF image strips.</summary>
public enum TiffEncodingCompression
{
    /// <summary>Uses the uncompressed writer default.</summary>
    Default = 0,

    /// <summary>Writes the samples without compression.</summary>
    Uncompressed = 1,

    /// <summary>Writes LZW, using horizontal differencing for red-green-blue-alpha.</summary>
    Lzw = 5,

    /// <summary>Writes independently zlib-compressed strips, using horizontal differencing for red-green-blue-alpha.</summary>
    Deflate = 8,

    /// <summary>Writes PackBits run-length encoding independently for each row.</summary>
    PackBits = 32_773,

    /// <summary>Writes each strip as an independent Zstandard frame, using the LibTIFF extension.</summary>
    Zstandard = 50_000,
}
