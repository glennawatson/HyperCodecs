// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Ktx;

/// <summary>The sample domain in which stored color samples were associated with alpha.</summary>
internal enum KtxAlphaMode
{
    /// <summary>The stored color samples are already straight.</summary>
    Straight = 0,

    /// <summary>The stored samples are premultiplied linear values.</summary>
    Linear = 1,

    /// <summary>The stored samples are the sRGB encoding of premultiplied linear values.</summary>
    Srgb = 2,
}
