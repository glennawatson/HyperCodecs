// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Selects lossless compression for tiles in a FITS image.</summary>
public enum FitsTileCompression
{
    /// <summary>No tile compression.</summary>
    None = 0,

    /// <summary>Compresses samples in their normal big-endian order as GZIP_1.</summary>
    Gzip = 1,

    /// <summary>Groups bytes by significance before compression as GZIP_2.</summary>
    ShuffledGzip = 2,

    /// <summary>Compresses 8-, 16-, or 32-bit integer differences in RICE_1 blocks.</summary>
    Rice = 3,

    /// <summary>Compresses nonnegative integer masks with 24-bit values as PLIO_1.</summary>
    Plio = 4,

    /// <summary>Compresses two-dimensional integer tiles with the reversible HCOMPRESS_1 transform.</summary>
    HCompress = 5,
}
