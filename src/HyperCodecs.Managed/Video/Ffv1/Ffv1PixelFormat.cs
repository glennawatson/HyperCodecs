// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>The plane layouts accepted by the FFV1 writer.</summary>
public enum Ffv1PixelFormat
{
    /// <summary>One opaque grayscale plane.</summary>
    Gray8 = 0,

    /// <summary>Separate Y, Cb and Cr planes with no subsampling.</summary>
    LumaChroma444 = 1,

    /// <summary>One opaque grayscale plane with 9 to 16 bits per sample.</summary>
    Gray16 = 2,
}
