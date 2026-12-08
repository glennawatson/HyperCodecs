// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The texture of one hand-made block.</summary>
/// <param name="Constant">The difference of an intra block's constant coefficient from its prediction.</param>
/// <param name="Events">The coefficient events of a coded block; the last must end the block.</param>
internal sealed record Mpeg4TestBlock(int Constant, Mpeg4TestEvent[] Events)
{
    /// <summary>Gets a block with a constant coefficient only.</summary>
    /// <param name="constant">The constant coefficient difference.</param>
    /// <returns>The block.</returns>
    internal static Mpeg4TestBlock Flat(int constant) => new(constant, []);
}
