// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Selects the PDF predictor applied before Flate or LZW compression.</summary>
public enum PdfImagePredictor
{
    /// <summary>Does not identify a PDF predictor value.</summary>
    Unspecified = 0,

    /// <summary>Stores the original bytes.</summary>
    None = 1,

    /// <summary>Stores the modular difference from the previous sample in each component.</summary>
    TiffHorizontal = 2,

    /// <summary>Stores the original bytes with a PNG filter tag per row.</summary>
    PngNone = 10,

    /// <summary>Predicts each byte from the matching byte in the previous pixel.</summary>
    PngSub = 11,

    /// <summary>Predicts each byte from the matching byte in the previous row.</summary>
    PngUp = 12,

    /// <summary>Predicts each byte from the average of its left and upper neighbours.</summary>
    PngAverage = 13,

    /// <summary>Uses the PNG Paeth predictor on each row.</summary>
    PngPaeth = 14,

    /// <summary>Chooses a PNG filter independently for each row.</summary>
    PngOptimum = 15,
}
