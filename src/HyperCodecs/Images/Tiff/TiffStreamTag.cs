// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The directory tags needed for segment-by-segment streaming.</summary>
internal enum TiffStreamTag
{
    /// <summary>Columns per page.</summary>
    Width = 256,

    /// <summary>Rows per page.</summary>
    Height = 257,

    /// <summary>Bit depth of each channel.</summary>
    BitsPerSample = 258,

    /// <summary>The segment compression.</summary>
    Compression = 259,

    /// <summary>The meaning of the samples.</summary>
    Photometric = 262,

    /// <summary>The order of packed bits.</summary>
    FillOrder = 266,

    /// <summary>File locations of strips.</summary>
    StripOffsets = 273,

    /// <summary>The channel count.</summary>
    SamplesPerPixel = 277,

    /// <summary>The height of a strip.</summary>
    RowsPerStrip = 278,

    /// <summary>Lengths of strips.</summary>
    StripLengths = 279,

    /// <summary>How channels are interleaved.</summary>
    PlanarConfiguration = 284,

    /// <summary>The option bits for Group 3 fax compression.</summary>
    T4Options = 292,

    /// <summary>The option bits for Group 4 fax compression.</summary>
    T6Options = 293,

    /// <summary>Horizontal differencing applied before compression.</summary>
    Predictor = 317,

    /// <summary>The width of one tile.</summary>
    TileWidth = 322,

    /// <summary>The height of one tile.</summary>
    TileHeight = 323,

    /// <summary>File locations of tiles.</summary>
    TileOffsets = 324,

    /// <summary>Lengths of tiles.</summary>
    TileLengths = 325,

    /// <summary>The meaning of the additional channels.</summary>
    ExtraSamples = 338,

    /// <summary>The integer or floating-point representation of each sample.</summary>
    SampleFormat = 339,

    /// <summary>The shared tables-only JPEG datastream.</summary>
    JpegTables = 347,

    /// <summary>The luma-chroma luma coefficients.</summary>
    LumaChromaCoefficients = 529,

    /// <summary>Luma samples per chroma sample, horizontally and vertically.</summary>
    LumaChromaSubsampling = 530,

    /// <summary>Whether chroma is centered or cosited.</summary>
    LumaChromaPositioning = 531,

    /// <summary>The reference code pairs for all three components.</summary>
    ReferenceBlackWhite = 532,
}
