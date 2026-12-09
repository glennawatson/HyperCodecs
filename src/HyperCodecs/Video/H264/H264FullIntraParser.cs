// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Reads the prediction modes of Intra4x4, Intra8x8 and switching intra macroblocks (clauses 8.3.1.1 and 8.3.2.1 of ITU-T H.264).</summary>
internal static class H264FullIntraParser
{
    /// <summary>The prediction mode that predicts from the average of the neighbours.</summary>
    internal const int AverageMode = 2;

    /// <summary>The mode value that says the predicted mode is not usable and the average mode applies.</summary>
    private const int NotUsable = -1;

    /// <summary>Reads the prediction modes of the blocks of a macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="eight">Whether the macroblock predicts 8x8 blocks.</param>
    internal static void ReadModes(H264FullSlice slice, bool eight)
    {
        var count = eight ? H264FullPicture.QuartersPerMacroblock : H264FullPicture.BlocksPerMacroblock;
        var size = eight ? H264FullTables.BigBlockSize : H264FullTables.BlockSize;
        for (var index = 0; index < count; index++)
        {
            var x = eight ? (index & 1) * size : H264Tables.BlockColumn[index] * size;
            var y = eight ? (index >> 1) * size : H264Tables.BlockRow[index] * size;
            var predicted = Predict(slice, x, y, eight);
            var remaining = slice.Entropy.ReadIntraMode(slice);
            StoreMode(slice, new(x, y, size, size), ModeOf(remaining, predicted));
        }
    }

    /// <summary>Works out the prediction mode of a block from the coded mode and the predicted mode.</summary>
    /// <param name="remaining">The coded remaining mode, or a negative number when the predicted mode is used.</param>
    /// <param name="predicted">The predicted mode.</param>
    /// <returns>The mode.</returns>
    private static int ModeOf(int remaining, int predicted)
    {
        if (remaining < 0)
        {
            return predicted;
        }

        return remaining < predicted ? remaining : remaining + 1;
    }

    /// <summary>Stores the mode of a block for each 4x4 block it covers.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="area">The block.</param>
    /// <param name="mode">The mode.</param>
    private static void StoreMode(H264FullSlice slice, H264FullArea area, int mode)
    {
        var first = slice.Macroblock.Address * H264FullPicture.BlocksPerMacroblock;
        for (var row = area.Y >> 2; row < (area.Y + area.Height) >> 2; row++)
        {
            for (var column = area.X >> 2; column < (area.X + area.Width) >> 2; column++)
            {
                slice.Picture.IntraModes[first + (row * H264FullTables.BlocksAcross) + column] = (sbyte)mode;
            }
        }
    }

    /// <summary>Works out the predicted prediction mode of a block from its neighbours.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="x">The column of the block.</param>
    /// <param name="y">The row of the block.</param>
    /// <param name="eight">Whether the block is 8x8.</param>
    /// <returns>The mode.</returns>
    private static int Predict(H264FullSlice slice, int x, int y, bool eight)
    {
        var left = ModeAt(slice, x - 1, y, eight, true);
        var above = ModeAt(slice, x, y - 1, eight, false);
        return left == NotUsable || above == NotUsable ? AverageMode : Math.Min(left, above);
    }

    /// <summary>Gets the prediction mode of the block next to a block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="x">The column of the neighbouring sample.</param>
    /// <param name="y">The row of the neighbouring sample.</param>
    /// <param name="eight">Whether the current block is 8x8.</param>
    /// <param name="isLeft">Whether the neighbour is to the left rather than above.</param>
    /// <returns>The mode, or <see cref="NotUsable"/> when the average mode applies to the whole prediction.</returns>
    private static int ModeAt(H264FullSlice slice, int x, int y, bool eight, bool isLeft)
    {
        var location = H264FullNeighbours.Locate(slice, x, y, H264FullTables.MacroblockSize, H264FullTables.MacroblockSize);
        if (!location.IsAvailable)
        {
            return NotUsable;
        }

        var picture = slice.Picture;
        var kind = location.Address == slice.Macroblock.Address ? slice.Macroblock.Kind : picture.Kind[location.Address];
        if (IsExcluded(slice, kind))
        {
            return NotUsable;
        }

        if (kind is not (H264FullKind.Intra4x4 or H264FullKind.Intra8x8 or H264FullKind.SwitchingIntra))
        {
            return AverageMode;
        }

        var block = RasterIndex(location, eight && kind != H264FullKind.Intra8x8, isLeft);
        block += LowerBlockOffset(slice, location, kind, y, eight && isLeft);
        return picture.IntraModes[(location.Address * H264FullPicture.BlocksPerMacroblock) + block];
    }

    /// <summary>Works out how far down the left neighbour is read for the second 8x8 block of a frame macroblock next to a field macroblock of 4x4 blocks (equation 8-73).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="location">The location of the neighbouring sample.</param>
    /// <param name="kind">The kind of the neighbouring macroblock.</param>
    /// <param name="y">The row of the current block.</param>
    /// <param name="isEightLeft">Whether the current block is 8x8 and the neighbour is to its left.</param>
    /// <returns>The raster offset to add to the index of the block.</returns>
    private static int LowerBlockOffset(H264FullSlice slice, H264FullLocation location, H264FullKind kind, int y, bool isEightLeft)
    {
        var isSecondBlock = isEightLeft && kind == H264FullKind.Intra4x4 && y == H264FullTables.BigBlockSize;
        var applies = isSecondBlock && slice.MacroblockAdaptiveFrameField && !slice.Macroblock.Field && slice.Picture.FieldMacroblock[location.Address];
        return applies ? H264FullTables.BlocksAcross : 0;
    }

    /// <summary>Finds the 4x4 block of a neighbouring macroblock that holds the mode to use.</summary>
    /// <param name="location">The location of the neighbouring sample.</param>
    /// <param name="takeNearestQuarter">Whether a block of 8x8 samples looks at a macroblock coded in 4x4 blocks.</param>
    /// <param name="isLeft">Whether the neighbour is to the left rather than above.</param>
    /// <returns>The raster index of the block.</returns>
    private static int RasterIndex(H264FullLocation location, bool takeNearestQuarter, bool isLeft)
    {
        if (!takeNearestQuarter)
        {
            return ((location.Y >> 2) * H264FullTables.BlocksAcross) + (location.X >> 2);
        }

        // A block of 8x8 samples takes the mode of the 4x4 block next to it: the one at the top right of the neighbour on the left, or at the bottom left of the one above.
        var column = ((location.X >> 3) << 1) + (isLeft ? 1 : 0);
        var row = ((location.Y >> 3) << 1) + (isLeft ? 0 : 1);
        return (row * H264FullTables.BlocksAcross) + column;
    }

    /// <summary>Checks whether constrained intra prediction keeps a neighbouring macroblock from supplying a prediction mode.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="kind">The kind of the neighbouring macroblock.</param>
    /// <returns>Whether the neighbour is excluded.</returns>
    private static bool IsExcluded(H264FullSlice slice, H264FullKind kind)
    {
        if (!slice.PictureParameterSet.ConstrainedIntraPrediction)
        {
            return false;
        }

        return kind.IsOffLimitsToIntra(slice.Macroblock.Kind);
    }
}
