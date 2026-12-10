// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>What a gradient shows beyond its ends.</summary>
public enum ImageGradientSpread
{
    /// <summary>The end colours continue.</summary>
    Pad = 0,

    /// <summary>The gradient starts again from its first colour.</summary>
    Repeat = 1,

    /// <summary>The gradient runs back and forth.</summary>
    Reflect = 2,
}
