// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Identifies the supported monochrome TIFF-FX write profiles.</summary>
public enum TiffFaxProfile
{
    /// <summary>No encoding profile is selected.</summary>
    None = 0,

    /// <summary>Minimal fax with one-dimensional T.4 Modified Huffman coding.</summary>
    Minimal = 1,

    /// <summary>Extended fax written with two-dimensional T.6 coding.</summary>
    Extended = 2,
}
