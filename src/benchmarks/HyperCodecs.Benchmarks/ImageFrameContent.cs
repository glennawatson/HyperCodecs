// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Benchmarks;

/// <summary>The pixels an image benchmark works on.</summary>
public enum ImageFrameContent
{
    /// <summary>Random colours with random alpha, so every pixel takes the general path.</summary>
    Translucent = 0,

    /// <summary>Random colours with full alpha, like a photograph.</summary>
    Opaque = 1,
}
