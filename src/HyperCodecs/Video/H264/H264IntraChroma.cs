// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The four chroma prediction modes of clause 8.3.4 of ITU-T H.264, for a chroma block of 8x8 samples (4:2:0 video).</summary>
internal static class H264IntraChroma
{
    /// <summary>The neighbouring-sample average mode (DC in H.264).</summary>
    internal const int NeighbourAverage = 0;

    /// <summary>The horizontal mode.</summary>
    internal const int Horizontal = 1;

    /// <summary>The vertical mode.</summary>
    internal const int Vertical = 2;

    /// <summary>The plane mode.</summary>
    internal const int Plane = 3;

    /// <summary>The size of the block.</summary>
    private const int Size = 8;

    /// <summary>Half the size of the block.</summary>
    private const int Half = 4;

    /// <summary>The prediction of a block with no neighbours.</summary>
    private const int Mid = 128;

    /// <summary>The 4x4 blocks along each side of the chroma block.</summary>
    private const int Quads = 2;

    /// <summary>The shift of the mean of eight neighbours.</summary>
    private const int BothShift = 3;

    /// <summary>The rounding of the mean of four neighbours.</summary>
    private const int OneRound = 2;

    /// <summary>The shift of the mean of four neighbours.</summary>
    private const int OneShift = 2;

    /// <summary>The multiplier of the plane gradients for 4:2:0 video.</summary>
    private const int PlaneScale = 34;

    /// <summary>Predicts a chroma block into the picture.</summary>
    /// <param name="plane">The chroma plane.</param>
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
                PredictFromNeighbourAverages(plane, offset, stride, neighbours);
                break;
            }

            default:
            {
                H264IntraBlocks.PredictPlane(plane, offset, stride, Size, PlaneScale);
                break;
            }
        }
    }

    /// <summary>Predicts each 4x4 block separately from its neighbouring samples.</summary>
    /// <param name="plane">The chroma plane.</param>
    /// <param name="offset">The index of the block's first sample.</param>
    /// <param name="stride">The bytes in a row.</param>
    /// <param name="neighbours">Which neighbours may be used.</param>
    private static void PredictFromNeighbourAverages(byte[] plane, int offset, int stride, H264Neighbours neighbours)
    {
        for (var row = 0; row < Quads; row++)
        {
            for (var column = 0; column < Quads; column++)
            {
                PredictBlockAverage(plane, offset, stride, row, column, neighbours);
            }
        }
    }

    /// <summary>Fills one 4x4 block with its neighbouring-sample average.</summary>
    /// <param name="plane">The chroma plane.</param>
    /// <param name="offset">The index of the chroma block's first sample.</param>
    /// <param name="stride">The bytes in a row.</param>
    /// <param name="row">The row of the 4x4 block, 0 or 1.</param>
    /// <param name="column">The column of the 4x4 block, 0 or 1.</param>
    /// <param name="neighbours">Which neighbours may be used.</param>
    private static void PredictBlockAverage(byte[] plane, int offset, int stride, int row, int column, H264Neighbours neighbours)
    {
        var start = offset + (row * Half * stride) + (column * Half);
        var topSum = 0;
        var leftSum = 0;
        for (var index = 0; index < Half; index++)
        {
            topSum += neighbours.Top ? plane[start - (row * Half * stride) - stride + index] : 0;
            leftSum += neighbours.Left ? plane[start + (index * stride) - (column * Half) - 1] : 0;
        }

        var averageSample = AverageNeighbourSamples(row, column, topSum, leftSum, neighbours);
        for (var y = 0; y < Half; y++)
        {
            plane.AsSpan(start + (y * stride), Half).Fill((byte)averageSample);
        }
    }

    /// <summary>Averages the neighbouring samples selected for a 4x4 chroma block.</summary>
    /// <param name="row">The row of the 4x4 block, 0 or 1.</param>
    /// <param name="column">The column of the 4x4 block, 0 or 1.</param>
    /// <param name="topSum">The sum of the four samples above this column.</param>
    /// <param name="leftSum">The sum of the four samples beside this row.</param>
    /// <param name="neighbours">Which neighbours may be used.</param>
    /// <returns>The predicted sample.</returns>
    private static int AverageNeighbourSamples(int row, int column, int topSum, int leftSum, H264Neighbours neighbours)
    {
        if (row == column && neighbours.Top && neighbours.Left)
        {
            return (topSum + leftSum + Half) >> BothShift;
        }

        // The block beside the top edge prefers the top samples; the other three prefer the left samples.
        return row == 0 && column == 1 ? OneSided(topSum, leftSum, neighbours.Top, neighbours.Left) : OneSided(leftSum, topSum, neighbours.Left, neighbours.Top);
    }

    /// <summary>Takes the mean of one side's samples, or the other's when the first is missing.</summary>
    /// <param name="preferred">The sum of the preferred side's samples.</param>
    /// <param name="other">The sum of the other side's samples.</param>
    /// <param name="preferredAvailable">Whether the preferred side can be used.</param>
    /// <param name="otherAvailable">Whether the other side can be used.</param>
    /// <returns>The value.</returns>
    private static int OneSided(int preferred, int other, bool preferredAvailable, bool otherAvailable)
    {
        if (preferredAvailable)
        {
            return (preferred + OneRound) >> OneShift;
        }

        return otherAvailable ? (other + OneRound) >> OneShift : Mid;
    }
}
