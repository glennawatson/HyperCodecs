// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>The curve that weighs nearby source pixels when an image changes size. Wider curves are sharper and slower.</summary>
public enum ImageResampleKernel
{
    /// <summary>Averages the source pixels each result pixel covers, reaching half a pixel. Best for reducing by large factors.</summary>
    Box = 0,

    /// <summary>Straight-line weights reaching one pixel: bilinear interpolation.</summary>
    Triangle = 1,

    /// <summary>The cubic of Keys (1981) with a = -0.5, reaching two pixels. Sharp, with slight ringing at hard edges.</summary>
    CatmullRom = 2,

    /// <summary>The cubic of Mitchell and Netravali (1988) with B = C = 1/3, reaching two pixels. Softer than Catmull-Rom, with less ringing.</summary>
    Mitchell = 3,

    /// <summary>A sinc windowed by a wider sinc, reaching three pixels. The sharpest, and the slowest.</summary>
    Lanczos3 = 4,
}
