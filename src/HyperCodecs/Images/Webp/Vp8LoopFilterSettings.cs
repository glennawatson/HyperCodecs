// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The loop filter settings from RFC 6386 §9.4 for a standalone keyframe.</summary>
/// <param name="Simple">Whether filtering applies only to luma and uses the simple kernel.</param>
/// <param name="Level">The base filter strength.</param>
/// <param name="Sharpness">The frame-wide sharpness setting.</param>
/// <param name="IntraDelta">The adjustment for an intra-coded macroblock.</param>
/// <param name="SubblockDelta">The extra adjustment for individually predicted luma subblocks.</param>
internal readonly record struct Vp8LoopFilterSettings(bool Simple, int Level, int Sharpness, int IntraDelta, int SubblockDelta)
{
    /// <summary>The number of bits in a filter level or signed delta magnitude.</summary>
    private const int LevelBits = 6;

    /// <summary>The number of bits in the frame sharpness setting.</summary>
    private const int SharpnessBits = 3;

    /// <summary>The number of reference deltas, or mode deltas, defined for VP8.</summary>
    private const int DeltaCount = 4;

    /// <summary>Reads whether and how to filter. Non-intra deltas do not affect the keyframe but must be consumed.</summary>
    /// <param name="bits">The control partition decoder.</param>
    /// <returns>The keyframe's loop filter settings.</returns>
    internal static Vp8LoopFilterSettings Read(scoped ref Vp8Boolean bits)
    {
        var simple = bits.Flag();
        var level = bits.Literal(LevelBits);
        var sharpness = bits.Literal(SharpnessBits);
        if (!bits.Flag() || !bits.Flag())
        {
            return new(simple, level, sharpness, 0, 0);
        }

        var intra = ReadDeltas(ref bits);
        var subblock = ReadDeltas(ref bits);
        return new(simple, level, sharpness, intra, subblock);
    }

    /// <summary>Reads four deltas in wire order and retains the first keyframe entry.</summary>
    /// <param name="bits">The control partition decoder.</param>
    /// <returns>The intra reference or subblock prediction mode adjustment.</returns>
    private static int ReadDeltas(scoped ref Vp8Boolean bits)
    {
        var keyframe = bits.OptionalSigned(LevelBits);
        for (var index = 1; index < DeltaCount; index++)
        {
            _ = bits.OptionalSigned(LevelBits);
        }

        return keyframe;
    }
}
