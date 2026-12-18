// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The four Intra 16x16 prediction modes of clause 8.3.3 of ITU-T H.264, for a luma block of 16x16 samples.</summary>
internal static class H264Intra16x16
{
    /// <summary>The vertical mode.</summary>
    internal const int Vertical = 0;

    /// <summary>The horizontal mode.</summary>
    internal const int Horizontal = 1;

    /// <summary>The neighbouring-sample average mode (DC in H.264).</summary>
    internal const int NeighbourAverage = 2;

    /// <summary>The plane mode.</summary>
    internal const int Plane = 3;

    /// <summary>The size of the block.</summary>
    private const int Size = 16;

    /// <summary>The prediction of a block with no neighbours.</summary>
    private const int Mid = 128;

    /// <summary>Half the size of the block.</summary>
    private const int Half = 8;

    /// <summary>The shift of the mean of 32 neighbours.</summary>
    private const int BothShift = 5;

    /// <summary>The shift of the mean of 16 neighbours.</summary>
    private const int OneShift = 4;

    /// <summary>The multiplier of the plane gradients.</summary>
    private const int PlaneScale = 5;

    /// <summary>Predicts a 16x16 block into the picture.</summary>
    /// <param name="plane">The luma plane.</param>
    /// <param name="offset">The index of the block's first sample.</param>
    /// <param name="stride">The bytes in a row.</param>
    /// <param name="mode">The prediction mode.</param>
    /// <param name="neighbours">Which neighbours may be used.</param>
    /// <exception cref="InvalidDataException">The mode reads samples that are not available.</exception>
    internal static void Predict(byte[] plane, int offset, int stride, int mode, H264Neighbours neighbours)
    {
        if (mode != NeighbourAverage)
        {
            H264IntraBlocks.RequireNeighbours(mode, Vertical, Horizontal, neighbours);
        }

        switch (mode)
        {
            case Vertical:
            {
                H264IntraBlocks.CopyAbove(plane, offset, stride, Size);
                break;
            }

            case Horizontal:
            {
                H264IntraBlocks.ReplicateLeft(plane, offset, stride, Size);
                break;
            }

            case NeighbourAverage:
            {
                var averageSample = AverageNeighbourSamples(plane, offset, stride, neighbours);
                for (var y = 0; y < Size; y++)
                {
                    plane.AsSpan(offset + (y * stride), Size).Fill((byte)averageSample);
                }

                break;
            }

            default:
            {
                H264IntraBlocks.PredictPlane(plane, offset, stride, Size, PlaneScale);
                break;
            }
        }
    }

    /// <summary>Averages the samples on the available edges.</summary>
    /// <param name="plane">The luma plane.</param>
    /// <param name="offset">The index of the block's first sample.</param>
    /// <param name="stride">The bytes in a row.</param>
    /// <param name="neighbours">Which neighbours may be used.</param>
    /// <returns>The value every sample takes.</returns>
    private static int AverageNeighbourSamples(byte[] plane, int offset, int stride, H264Neighbours neighbours)
    {
        var topSum = 0;
        var leftSum = 0;
        for (var index = 0; index < Size; index++)
        {
            topSum += neighbours.Top ? plane[offset - stride + index] : 0;
            leftSum += neighbours.Left ? plane[offset + (index * stride) - 1] : 0;
        }

        if (neighbours.Top && neighbours.Left)
        {
            return (topSum + leftSum + Size) >> BothShift;
        }

        if (neighbours.Left)
        {
            return (leftSum + Half) >> OneShift;
        }

        return neighbours.Top ? (topSum + Half) >> OneShift : Mid;
    }
}
