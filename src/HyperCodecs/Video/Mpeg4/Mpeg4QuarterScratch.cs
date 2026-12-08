// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The work buffers of the quarter sample interpolation, sized for the largest block.</summary>
internal sealed class Mpeg4QuarterScratch
{
    /// <summary>Gets the samples filtered horizontally, with one more row than the block.</summary>
    internal byte[] HalfHorizontal { get; } = new byte[(Mpeg4Constants.MacroblockSide + 1) * Mpeg4Constants.MacroblockSide];

    /// <summary>Gets the samples filtered horizontally and then vertically.</summary>
    internal byte[] HalfBoth { get; } = new byte[Mpeg4Constants.MacroblockSide * Mpeg4Constants.MacroblockSide];

    /// <summary>Gets the samples filtered in one direction.</summary>
    internal byte[] Half { get; } = new byte[Mpeg4Constants.MacroblockSide * Mpeg4Constants.MacroblockSide];

    /// <summary>Gets the finished prediction before it is combined with the picture.</summary>
    internal byte[] Result { get; } = new byte[Mpeg4Constants.MacroblockSide * Mpeg4Constants.MacroblockSide];
}
