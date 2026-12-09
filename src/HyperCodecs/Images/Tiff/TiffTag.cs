// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Baseline TIFF 6.0 fields and decoding extensions.</summary>
internal enum TiffTag
{
    /// <summary>No identified field.</summary>
    None = 0,

    /// <summary>The image width.</summary>
    Width = 256,

    /// <summary>The image height.</summary>
    Height = 257,

    /// <summary>The bit depth of each component.</summary>
    BitsPerSample = 258,

    /// <summary>The strip or tile codec.</summary>
    Compression = 259,

    /// <summary>The interpretation of the component values.</summary>
    Photometric = 262,

    /// <summary>The order of bits inside a byte.</summary>
    FillOrder = 266,

    /// <summary>Offsets of encoded strips.</summary>
    StripOffsets = 273,

    /// <summary>Components stored per pixel.</summary>
    SamplesPerPixel = 277,

    /// <summary>The height of a full strip.</summary>
    RowsPerStrip = 278,

    /// <summary>Encoded strip lengths.</summary>
    StripByteCounts = 279,

    /// <summary>The horizontal sample density.</summary>
    XResolution = 282,

    /// <summary>The vertical sample density.</summary>
    YResolution = 283,

    /// <summary>The ordering of samples in strips or tiles.</summary>
    PlanarConfiguration = 284,

    /// <summary>The T.4 compression flags.</summary>
    T4Options = 292,

    /// <summary>The T.6 compression flags.</summary>
    T6Options = 293,

    /// <summary>The physical or relative unit for the sample densities.</summary>
    ResolutionUnit = 296,

    /// <summary>The prediction transform of encoded samples.</summary>
    Predictor = 317,

    /// <summary>The red-green-blue palette with planar 16-bit entries.</summary>
    ColorMap = 320,

    /// <summary>The stored tile width.</summary>
    TileWidth = 322,

    /// <summary>The stored tile height.</summary>
    TileHeight = 323,

    /// <summary>Offsets of encoded tiles.</summary>
    TileOffsets = 324,

    /// <summary>Encoded tile lengths.</summary>
    TileByteCounts = 325,

    /// <summary>The ink set of a separated image.</summary>
    InkSet = 332,

    /// <summary>The interpretation of extra samples.</summary>
    ExtraSamples = 338,

    /// <summary>The numerical representation of each sample.</summary>
    SampleFormat = 339,

    /// <summary>The global JPEG table datastream defined by TIFF Technical Note 2.</summary>
    JpegTables = 347,

    /// <summary>The luma-chroma luma coefficients.</summary>
    LumaChromaCoefficients = 529,

    /// <summary>The horizontal and vertical factors of chroma subsampling.</summary>
    LumaChromaSubsampling = 530,

    /// <summary>The spatial relationship between the chroma and luma samples.</summary>
    LumaChromaPositioning = 531,

    /// <summary>The reference black and white code values of each component.</summary>
    ReferenceBlackWhite = 532,
}
