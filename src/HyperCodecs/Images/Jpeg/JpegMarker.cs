// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Marker codes from T.81 Table B.1.</summary>
internal enum JpegMarker
{
    /// <summary>Baseline Huffman discrete cosine transform.</summary>
    StartOfFrame0 = 0xC0,

    /// <summary>Extended sequential Huffman discrete cosine transform.</summary>
    StartOfFrame1 = 0xC1,

    /// <summary>Progressive Huffman discrete cosine transform.</summary>
    StartOfFrame2 = 0xC2,

    /// <summary>Non-differential Huffman lossless.</summary>
    StartOfFrame3 = 0xC3,

    /// <summary>Defines Huffman entropy tables.</summary>
    DefineHuffmanTable = 0xC4,

    /// <summary>Extended sequential arithmetic discrete cosine transform.</summary>
    StartOfFrame9 = 0xC9,

    /// <summary>Progressive arithmetic discrete cosine transform.</summary>
    StartOfFrame10 = 0xCA,

    /// <summary>Defines arithmetic coding conditioning tables.</summary>
    DefineArithmeticConditioning = 0xCC,

    /// <summary>Differential arithmetic lossless.</summary>
    StartOfFrame15 = 0xCF,

    /// <summary>First restart marker.</summary>
    DefineRestart0 = 0xD0,

    /// <summary>Last restart marker.</summary>
    DefineRestart7 = 0xD7,

    /// <summary>Starts a JPEG image.</summary>
    StartOfImage = 0xD8,

    /// <summary>Ends a JPEG image.</summary>
    EndOfImage = 0xD9,

    /// <summary>Starts an entropy-coded scan.</summary>
    StartOfScan = 0xDA,

    /// <summary>Defines the inverse discrete cosine transform quantisation tables.</summary>
    DefineQuantisationTable = 0xDB,

    /// <summary>Declares the number of image lines at the end of the first scan.</summary>
    DefineNumberOfLines = 0xDC,

    /// <summary>Declares the entropy restart interval.</summary>
    DefineRestartInterval = 0xDD,

    /// <summary>The first application marker.</summary>
    Application0 = 0xE0,

    /// <summary>The APP1 marker used by formats including QuickTime Motion JPEG A.</summary>
    Application1 = 0xE1,

    /// <summary>The application marker used by Adobe to signal the color transform.</summary>
    Application14 = 0xEE,

    /// <summary>The last application marker.</summary>
    Application15 = 0xEF,

    /// <summary>Contains a comment.</summary>
    Comment = 0xFE,
}
