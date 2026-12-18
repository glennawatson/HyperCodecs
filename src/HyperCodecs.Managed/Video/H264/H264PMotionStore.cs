// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Records the motion of P slice partitions in the picture so the partitions and macroblocks that follow can predict from it.</summary>
internal static class H264PMotionStore
{
    /// <summary>The 4x4 blocks along a macroblock side.</summary>
    private const int Side = 4;

    /// <summary>The 4x4 blocks along the side of an 8x8 partition.</summary>
    private const int Half = 2;

    /// <summary>The largest size of a motion vector difference kept for the contexts.</summary>
    private const int MaxStoredMotionVectorDifference = 255;

    /// <summary>Records the vector, reference index and reference picture of a partition.</summary>
    /// <param name="picture">The picture being decoded.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="referenceIndex">The reference index.</param>
    /// <param name="referencePictureIdentifier">The unique number of the reference picture.</param>
    /// <param name="vector">The motion vector.</param>
    internal static void Store(H264Picture picture, int address, H264Partition partition, int referenceIndex, int referencePictureIdentifier, MotionVector vector)
    {
        for (var r = partition.Row; r < partition.Row + partition.Height; r++)
        {
            for (var c = partition.Column; c < partition.Column + partition.Width; c++)
            {
                var index = (address * H264Picture.BlocksPerMacroblock) + (r * Side) + c;
                picture.MotionVectorX[index] = (short)vector.X;
                picture.MotionVectorY[index] = (short)vector.Y;
                var group = (address * H264Picture.GroupsPerMacroblock) + ((r >> 1) * Half) + (c >> 1);
                picture.ReferenceIndex[group] = (sbyte)referenceIndex;
                picture.ReferenceUniqueIdentifier[group] = referencePictureIdentifier;
            }
        }
    }

    /// <summary>Records the sizes of the motion vector difference of a partition, which the CABAC contexts of later partitions read.</summary>
    /// <param name="picture">The picture being decoded.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="partition">The partition.</param>
    /// <param name="difference">The motion vector difference that was read.</param>
    internal static void StoreDifference(H264Picture picture, int address, H264Partition partition, MotionVector difference)
    {
        var x = (byte)Math.Min(Math.Abs(difference.X), MaxStoredMotionVectorDifference);
        var y = (byte)Math.Min(Math.Abs(difference.Y), MaxStoredMotionVectorDifference);
        for (var r = partition.Row; r < partition.Row + partition.Height; r++)
        {
            for (var c = partition.Column; c < partition.Column + partition.Width; c++)
            {
                var index = (address * H264Picture.BlocksPerMacroblock) + (r * Side) + c;
                picture.MotionVectorDifferenceX[index] = x;
                picture.MotionVectorDifferenceY[index] = y;
            }
        }
    }
}
