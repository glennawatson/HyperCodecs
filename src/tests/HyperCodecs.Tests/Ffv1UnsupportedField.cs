// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The fields that an FFV1 configuration record has and the decoder does not support.</summary>
public enum Ffv1UnsupportedField
{
    /// <summary>A version other than 3.</summary>
    Version = 0,

    /// <summary>A micro version before the stable ones.</summary>
    MicroVersion = 1,

    /// <summary>An entropy coder that does not exist.</summary>
    Coder = 2,

    /// <summary>A color space other than luma and chroma.</summary>
    ColorSpace = 3,

    /// <summary>A depth below 8 bits.</summary>
    ShallowDepth = 4,

    /// <summary>A depth above 16 bits.</summary>
    DeepDepth = 5,

    /// <summary>An extra plane.</summary>
    ExtraPlane = 6,

    /// <summary>Subsampled chroma.</summary>
    Subsampling = 7,

    /// <summary>A depth above 8 bits with the Golomb-Rice coder.</summary>
    RiceWide = 8,
}
