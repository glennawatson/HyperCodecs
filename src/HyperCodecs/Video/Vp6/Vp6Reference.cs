// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>The picture a VP6 macroblock predicts from.</summary>
internal enum Vp6Reference
{
    /// <summary>The picture being decoded, which intra macroblocks use for their first-coefficient prediction.</summary>
    Current = 0,

    /// <summary>The previous decoded picture.</summary>
    Previous = 1,

    /// <summary>The golden picture.</summary>
    Golden = 2,

    /// <summary>No neighbouring block, used for first-coefficient prediction at the picture edges.</summary>
    None = 3,
}
