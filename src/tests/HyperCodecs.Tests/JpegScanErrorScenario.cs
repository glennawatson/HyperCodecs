// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The malformed scan layouts checked by <see cref="JpegScanErrorTests"/>.</summary>
public enum JpegScanErrorScenario
{
    /// <summary>A scan that lists the same component twice.</summary>
    RepeatedComponent = 0,

    /// <summary>An interleaved scan that has too many blocks in a coded unit.</summary>
    TooManyBlocks = 1,

    /// <summary>A frame whose other components never appear in a scan.</summary>
    MissingComponent = 2,

    /// <summary>A scan that selects a Huffman table beyond the four available.</summary>
    InvalidHuffmanSelector = 3,

    /// <summary>A scan that selects a Huffman table that was never defined.</summary>
    UndefinedHuffmanTable = 4,

    /// <summary>A component that uses a quantisation table that was never defined.</summary>
    UndefinedQuantisation = 5,

    /// <summary>A progressive average scan that is sent twice.</summary>
    RepeatedProgressiveAverage = 6,

    /// <summary>A sequential scan that does not cover all coefficients.</summary>
    SequentialRange = 7,

    /// <summary>A progressive scan that mixes average and detail coefficients.</summary>
    MixedBand = 8,

    /// <summary>An interleaved progressive detail scan.</summary>
    InterleavedDetail = 9,

    /// <summary>A refinement scan that does not follow the approximation order.</summary>
    ApproximationOrder = 10,

    /// <summary>A second start-of-image marker between scans.</summary>
    ExtraStart = 11,

    /// <summary>A restart marker between scans.</summary>
    ExtraRestart = 12,

    /// <summary>A second frame header between scans.</summary>
    ExtraFrame = 13,
}
