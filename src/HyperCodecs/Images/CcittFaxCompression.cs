// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The coding and scan-line framing of a CCITT fax block.</summary>
public enum CcittFaxCompression
{
    /// <summary>One-dimensional run codes with each row beginning on a byte boundary, as in TIFF Compression 2.</summary>
    ModifiedHuffman = 0,

    /// <summary>T.4 run codes with a line synchronization code before each row.</summary>
    Group3OneDimensional = 1,

    /// <summary>T.4 run codes with a line synchronization code and coding tag before each row.</summary>
    Group3Mixed = 2,

    /// <summary>T.6 two-dimensional coding with a white reference row at the start of the block.</summary>
    Group4 = 3,
}
