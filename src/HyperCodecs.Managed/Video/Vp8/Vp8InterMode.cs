// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp8;

/// <summary>Macroblock inter prediction alternatives in tree leaf order.</summary>
internal enum Vp8InterMode
{
    /// <summary>Zero motion in both axes.</summary>
    Zero = 0,
    /// <summary>The highest weighted nonzero motion predictor.</summary>
    Nearest = 1,
    /// <summary>The next best nonzero motion predictor.</summary>
    Near = 2,
    /// <summary>A coded differential relative to the best reference vector.</summary>
    New = 3,
    /// <summary>Motion vectors coded separately across subblock groups.</summary>
    Split = 4,
}
