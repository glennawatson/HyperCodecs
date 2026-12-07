// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The Annex K slice layout and transmission order.</summary>
[Flags]
internal enum H263SliceMode
{
    /// <summary>Uses the ordinary layer of macroblock groups.</summary>
    None = 0,

    /// <summary>Allows slice headers in any order in the bitstream.</summary>
    ArbitraryOrder = 1 << 0,

    /// <summary>Uses a separate width for each rectangular slice.</summary>
    Rectangular = 1 << 1,

    /// <summary>Uses the Annex K slice layer instead of groups.</summary>
    Enabled = 1 << 2,
}
