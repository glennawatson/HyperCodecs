// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp8;

/// <summary>The prediction sources in loop-filter reference index order.</summary>
internal enum Vp8Reference
{
    /// <summary>The macroblock has no inter prediction reference.</summary>
    Intra = 0,
    /// <summary>The last picture retained for short-term prediction.</summary>
    Last = 1,
    /// <summary>The golden long-term reference picture.</summary>
    Golden = 2,
    /// <summary>The alternate long-term reference picture.</summary>
    Alternate = 3,
}
