// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The number of bits written for each byte-sized grayscale sample.</summary>
public enum PngGrayscaleDepth
{
    /// <summary>One bit, with samples from 0 through 1.</summary>
    One = 0,

    /// <summary>Two bits, with samples from 0 through 3.</summary>
    Two = 1,

    /// <summary>Four bits, with samples from 0 through 15.</summary>
    Four = 2,

    /// <summary>Eight bits, with samples from 0 through 255.</summary>
    Eight = 3,
}
