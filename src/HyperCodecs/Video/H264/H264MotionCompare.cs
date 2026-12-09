// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Tells whether the motion of two inter coded 4x4 blocks differs enough for the deblocking filter to give their edge strength 1 (clause 8.7.2.1 of ITU-T H.264).</summary>
internal static class H264MotionCompare
{
    /// <summary>The difference in a motion vector component, in quarter samples, that counts as different motion.</summary>
    private const int MotionLimit = 4;

    /// <summary>The 4x4 blocks along a macroblock side.</summary>
    private const int Side = 4;

    /// <summary>The 4x4 blocks along the side of an 8x8 group.</summary>
    private const int Half = 2;

    /// <summary>Tells whether every block of a macroblock has the same reference frames and vectors, so no edge inside it separates different motion.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="address">The macroblock.</param>
    /// <returns><see langword="true"/> when the reference frames and vectors of all its blocks are equal.</returns>
    internal static bool IsUniform(H264Picture picture, int address)
    {
        var vectors = address * H264Picture.BlocksPerMacroblock;
        var groups = address * H264Picture.GroupsPerMacroblock;
        return AllEqual(picture.Field0.MotionVectorX.AsSpan(vectors, H264Picture.BlocksPerMacroblock))
            && AllEqual(picture.Field0.MotionVectorY.AsSpan(vectors, H264Picture.BlocksPerMacroblock))
            && AllEqual(picture.Field1.MotionVectorX.AsSpan(vectors, H264Picture.BlocksPerMacroblock))
            && AllEqual(picture.Field1.MotionVectorY.AsSpan(vectors, H264Picture.BlocksPerMacroblock))
            && AllEqual(picture.Field0.ReferenceUniqueIdentifier.AsSpan(groups, H264Picture.GroupsPerMacroblock))
            && AllEqual(picture.Field1.ReferenceUniqueIdentifier.AsSpan(groups, H264Picture.GroupsPerMacroblock));
    }

    /// <summary>Tells whether every 8x8 group of a macroblock uses the same reference index in each list.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="address">The macroblock.</param>
    /// <returns><see langword="true"/> when the indices of the four groups are equal in both lists.</returns>
    internal static bool HasUniformIndices(H264Picture picture, int address)
    {
        var groups = address * H264Picture.GroupsPerMacroblock;
        return AllEqual(picture.Field0.ReferenceIndex.AsSpan(groups, H264Picture.GroupsPerMacroblock)) && AllEqual(picture.Field1.ReferenceIndex.AsSpan(groups, H264Picture.GroupsPerMacroblock));
    }

    /// <summary>Tells whether the motion of two blocks differs.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="first">One block.</param>
    /// <param name="second">The other block.</param>
    /// <returns><see langword="true"/> when they use different reference frames, a different number of vectors, or vectors that are far apart.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Differs(H264Picture picture, H264BlockAt first, H264BlockAt second) => Differs(Motion(picture, first), Motion(picture, second));

    /// <summary>Tells whether the motion of two blocks differs.</summary>
    /// <param name="firstMotion">One block's motion.</param>
    /// <param name="secondMotion">The other block's motion.</param>
    /// <returns><see langword="true"/> when they use different reference frames, a different number of vectors, or vectors that are far apart.</returns>
    internal static bool Differs(in H264BlockMotion firstMotion, in H264BlockMotion secondMotion)
    {
        if (firstMotion.Count != secondMotion.Count)
        {
            return true;
        }

        return firstMotion.Count == 1 ? firstMotion.OnlyUniqueIdentifier != secondMotion.OnlyUniqueIdentifier || Far(
            firstMotion.OnlyVector,
            secondMotion.OnlyVector) : PairDiffers(firstMotion, secondMotion);
    }

    /// <summary>Reads the motion of a 4x4 block for both lists.</summary>
    /// <param name="picture">The frame.</param>
    /// <param name="block">The block.</param>
    /// <returns>The reference frames and vectors.</returns>
    internal static H264BlockMotion Motion(H264Picture picture, H264BlockAt block)
    {
        var group = (block.Address * H264Picture.GroupsPerMacroblock) + ((block.Row >> 1) * Half) + (block.Column >> 1);
        var index = (block.Address * H264Picture.BlocksPerMacroblock) + (block.Row * Side) + block.Column;
        return new(
            picture.Field0.ReferenceUniqueIdentifier[group],
            new(picture.Field0.MotionVectorX[index], picture.Field0.MotionVectorY[index]),
            picture.Field1.ReferenceUniqueIdentifier[group],
            new(picture.Field1.MotionVectorX[index], picture.Field1.MotionVectorY[index]));
    }

    /// <summary>Compares two blocks that each use two vectors.</summary>
    /// <param name="firstMotion">One block's motion.</param>
    /// <param name="secondMotion">The other block's motion.</param>
    /// <returns><see langword="true"/> when they differ.</returns>
    private static bool PairDiffers(H264BlockMotion firstMotion, H264BlockMotion secondMotion)
    {
        var same = firstMotion.UniqueIdentifier0 == secondMotion.UniqueIdentifier0 && firstMotion.UniqueIdentifier1 == secondMotion.UniqueIdentifier1;
        if (!same && !(firstMotion.UniqueIdentifier0 == secondMotion.UniqueIdentifier1 && firstMotion.UniqueIdentifier1 == secondMotion.UniqueIdentifier0))
        {
            return true;
        }

        var straight = Far(firstMotion.Vector0, secondMotion.Vector0) || Far(firstMotion.Vector1, secondMotion.Vector1);
        var crossed = Far(firstMotion.Vector0, secondMotion.Vector1) || Far(firstMotion.Vector1, secondMotion.Vector0);
        if (firstMotion.UniqueIdentifier0 == firstMotion.UniqueIdentifier1)
        {
            return straight && crossed;
        }

        return same ? straight : crossed;
    }

    /// <summary>Tells whether every value of a run is the same as the first.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="values">The values.</param>
    /// <returns><see langword="true"/> when they are all equal.</returns>
    private static bool AllEqual<T>(ReadOnlySpan<T> values)
        where T : IEquatable<T> => values.IndexOfAnyExcept(values[0]) < 0;

    /// <summary>Tells whether two vectors are far enough apart to count as different motion.</summary>
    /// <param name="firstVector">One vector.</param>
    /// <param name="secondVector">The other vector.</param>
    /// <returns><see langword="true"/> when a component differs by a whole sample or more.</returns>
    private static bool Far(MotionVector firstVector, MotionVector secondVector) => Math.Abs(firstVector.X - secondVector.X) >= MotionLimit || Math.Abs(firstVector.Y - secondVector.Y) >= MotionLimit;
}
