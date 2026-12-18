// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Works out the boundary filtering strength between two 4x4 blocks (8.7.2.4).</summary>
internal static class H265BoundaryStrength
{
    /// <summary>The strength between an intra block and any neighbour.</summary>
    internal const int Intra = 2;

    /// <summary>The motion vector difference, in quarter samples, from which two vectors count as different.</summary>
    private const int VectorLimit = 4;

    /// <summary>Works out the strength of an edge.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="precedingBlockIndex">The grid index of the block on the left or above.</param>
    /// <param name="followingBlockIndex">The grid index of the block on the right or below.</param>
    /// <param name="precedingReferences">The reference lists of the slice that holds the P block.</param>
    /// <param name="followingReferences">The reference lists of the slice that holds the Q block.</param>
    /// <param name="transformEdge">Whether the edge is also a transform block edge.</param>
    /// <returns>0, 1 or 2.</returns>
    internal static int Of(
        H265Picture picture,
        int precedingBlockIndex,
        int followingBlockIndex,
        H265SliceReferences precedingReferences,
        H265SliceReferences followingReferences,
        bool transformEdge)
    {
        if (picture.Kind[precedingBlockIndex] == H265Picture.Intra || picture.Kind[followingBlockIndex] == H265Picture.Intra)
        {
            return Intra;
        }

        if (transformEdge && (((picture.Flags[precedingBlockIndex] | picture.Flags[followingBlockIndex]) & H265Picture.CodedFlag) != 0))
        {
            return 1;
        }

        return MotionDiffers(picture.Motion[precedingBlockIndex], precedingReferences, picture.Motion[followingBlockIndex], followingReferences) ? 1 : 0;
    }

    /// <summary>Tells whether the motion of two blocks differs enough to filter the edge between them.</summary>
    /// <param name="precedingMotion">The motion of the P block.</param>
    /// <param name="precedingReferences">The reference lists of the P block's slice.</param>
    /// <param name="followingMotion">The motion of the Q block.</param>
    /// <param name="followingReferences">The reference lists of the Q block's slice.</param>
    /// <returns><see langword="true"/> when the edge has strength 1.</returns>
    internal static bool MotionDiffers(
        H265PredictionUnitMotion precedingMotion,
        H265SliceReferences precedingReferences,
        H265PredictionUnitMotion followingMotion,
        H265SliceReferences followingReferences)
    {
        var precedingListCount = ListCount(precedingMotion);
        if (precedingListCount != ListCount(followingMotion))
        {
            return true;
        }

        return precedingListCount == 1
            ? SingleReference(precedingMotion, precedingReferences) != SingleReference(followingMotion, followingReferences) || Far(SingleVector(precedingMotion), SingleVector(followingMotion))
            : BidirectionalMotionDiffers(precedingMotion, precedingReferences, followingMotion, followingReferences);
    }

    /// <summary>Counts the reference lists a block predicts from.</summary>
    /// <param name="motion">The motion.</param>
    /// <returns>1 or 2 for an inter block.</returns>
    private static int ListCount(H265PredictionUnitMotion motion) => (motion.UsesList0 ? 1 : 0) + (motion.UsesList1 ? 1 : 0);

    /// <summary>Gets the picture order count of the one reference a block predicts from.</summary>
    /// <param name="motion">The motion.</param>
    /// <param name="references">The reference lists of the block's slice.</param>
    /// <returns>The picture order count.</returns>
    private static int SingleReference(H265PredictionUnitMotion motion, H265SliceReferences references) =>
        motion.UsesList0 ? references.PictureOrderCount0[motion.ReferenceIndex0] : references.PictureOrderCount1[motion.ReferenceIndex1];

    /// <summary>Gets the vector of the one list a block predicts from.</summary>
    /// <param name="motion">The motion.</param>
    /// <returns>The vector.</returns>
    private static MotionVector SingleVector(H265PredictionUnitMotion motion) => motion.UsesList0 ? motion.Vector0 : motion.Vector1;

    /// <summary>Compares the motion of two bi-predicted blocks.</summary>
    /// <param name="precedingMotion">The motion of the P block.</param>
    /// <param name="precedingReferences">The reference lists of the P block's slice.</param>
    /// <param name="followingMotion">The motion of the Q block.</param>
    /// <param name="followingReferences">The reference lists of the Q block's slice.</param>
    /// <returns><see langword="true"/> when the edge has strength 1.</returns>
    private static bool BidirectionalMotionDiffers(
        H265PredictionUnitMotion precedingMotion,
        H265SliceReferences precedingReferences,
        H265PredictionUnitMotion followingMotion,
        H265SliceReferences followingReferences)
    {
        var precedingPictureOrder0 = precedingReferences.PictureOrderCount0[precedingMotion.ReferenceIndex0];
        var precedingPictureOrder1 = precedingReferences.PictureOrderCount1[precedingMotion.ReferenceIndex1];
        var followingPictureOrder0 = followingReferences.PictureOrderCount0[followingMotion.ReferenceIndex0];
        var followingPictureOrder1 = followingReferences.PictureOrderCount1[followingMotion.ReferenceIndex1];
        var straight = Far(precedingMotion.Vector0, followingMotion.Vector0) || Far(precedingMotion.Vector1, followingMotion.Vector1);
        var crossed = Far(precedingMotion.Vector0, followingMotion.Vector1) || Far(precedingMotion.Vector1, followingMotion.Vector0);
        if (precedingPictureOrder0 == followingPictureOrder0 && precedingPictureOrder1 == followingPictureOrder1)
        {
            return precedingPictureOrder0 == precedingPictureOrder1 ? straight && crossed : straight;
        }

        if (precedingPictureOrder0 == followingPictureOrder1 && precedingPictureOrder1 == followingPictureOrder0)
        {
            return crossed;
        }

        return true;
    }

    /// <summary>Tells whether two vectors differ by a whole luma sample or more in either direction.</summary>
    /// <param name="firstVector">The first vector.</param>
    /// <param name="secondVector">The second vector.</param>
    /// <returns><see langword="true"/> when they are far apart.</returns>
    private static bool Far(MotionVector firstVector, MotionVector secondVector) =>
        Math.Abs(firstVector.X - secondVector.X) >= VectorLimit || Math.Abs(firstVector.Y - secondVector.Y) >= VectorLimit;
}
