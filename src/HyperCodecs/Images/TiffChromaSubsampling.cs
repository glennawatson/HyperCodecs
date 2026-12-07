// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Selects the horizontal and vertical spacing of centered chroma samples in a TIFF image.</summary>
public enum TiffChromaSubsampling
{
    /// <summary>Stores one chroma pair per pixel.</summary>
    Full = 0,

    /// <summary>Stores one chroma pair per two horizontal pixels.</summary>
    HalfHorizontal = 1,

    /// <summary>Stores one chroma pair per two-by-two group.</summary>
    HalfBoth = 2,

    /// <summary>Stores one chroma pair per four horizontal pixels.</summary>
    QuarterHorizontal = 3,

    /// <summary>Stores one chroma pair per four-by-two group.</summary>
    QuarterHorizontalHalfVertical = 4,

    /// <summary>Stores one chroma pair per four-by-four group.</summary>
    QuarterBoth = 5,
}
