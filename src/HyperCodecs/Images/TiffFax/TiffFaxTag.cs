// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.TiffFax;

/// <summary>Directory tags used to interpret the black-and-white fax profiles.</summary>
internal enum TiffFaxTag
{
    /// <summary>Identifies an image as a page of a document.</summary>
    NewSubfileType = 254,

    /// <summary>Sets the number of pixels in a scanline.</summary>
    ImageWidth = 256,

    /// <summary>Sets the number of scanlines in a page.</summary>
    ImageLength = 257,

    /// <summary>Sets the number of bits in each sample.</summary>
    BitsPerSample = 258,

    /// <summary>Identifies the strip compression.</summary>
    Compression = 259,

    /// <summary>Identifies whether zero samples are white or black.</summary>
    PhotometricInterpretation = 262,

    /// <summary>Identifies the bit order within a byte of compressed data.</summary>
    FillOrder = 266,

    /// <summary>Locates the strip payloads in the file.</summary>
    StripOffsets = 273,

    /// <summary>Sets the number of sample channels per pixel.</summary>
    SamplesPerPixel = 277,

    /// <summary>Sets the scanline count in a full strip.</summary>
    RowsPerStrip = 278,

    /// <summary>Sets the encoded length of each strip.</summary>
    StripByteCounts = 279,

    /// <summary>Sets the horizontal sample density.</summary>
    XResolution = 282,

    /// <summary>Sets the vertical sample density.</summary>
    YResolution = 283,

    /// <summary>Sets the Group 3 coding and end-of-line alignment.</summary>
    T4Options = 292,

    /// <summary>Sets the Group 4 coding options.</summary>
    T6Options = 293,

    /// <summary>Identifies the units of both resolution values.</summary>
    ResolutionUnit = 296,

    /// <summary>Stores the document page number and total.</summary>
    PageNumber = 297,

    /// <summary>Identifies differencing applied before compression.</summary>
    Predictor = 317,

    /// <summary>Locates tile payloads, which TIFF-FX does not use.</summary>
    TileOffsets = 324,

    /// <summary>Identifies channels beyond the required bilevel sample.</summary>
    ExtraSamples = 338,

    /// <summary>Identifies the numeric representation of each sample.</summary>
    SampleFormat = 339,

    /// <summary>Locates the optional fax session parameter directory.</summary>
    GlobalParametersImageFileDirectory = 400,

    /// <summary>Identifies the type of fax data stored in the file.</summary>
    ProfileType = 401,

    /// <summary>Identifies the fax profile that applies to the file.</summary>
    FaxProfile = 402,

    /// <summary>Lists the compression methods used in the file.</summary>
    CodingMethods = 403,
}
