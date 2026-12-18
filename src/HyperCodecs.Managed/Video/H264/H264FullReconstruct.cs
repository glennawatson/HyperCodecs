// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Reconstructs the samples of a macroblock into the frame from its prediction and residual.</summary>
internal static class H264FullReconstruct
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>Reconstructs the current macroblock.</summary>
    /// <param name="slice">The slice. The macroblock has been read, and for inter macroblocks its motion is stored in the picture.</param>
    internal static void Run(H264FullSlice slice)
    {
        switch (slice.Macroblock.Kind)
        {
            case H264FullKind.PulseCodeModulation:
                {
                    WritePulseCodeModulation(slice);
                    break;
                }

            case H264FullKind.Intra4x4 or H264FullKind.SwitchingIntra:
                {
                    ReconstructIntra(slice, false);
                    break;
                }

            case H264FullKind.Intra8x8:
                {
                    ReconstructIntra(slice, true);
                    break;
                }

            case H264FullKind.Intra16x16:
                {
                    ReconstructIntra16x16(slice);
                    break;
                }

            default:
                {
                    ReconstructInter(slice);
                    break;
                }
        }
    }

    /// <summary>Writes the samples of an I_PCM macroblock into the frame.</summary>
    /// <param name="slice">The slice.</param>
    private static void WritePulseCodeModulation(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        var source = 0;
        var planes = slice.ChromaArrayType == 0 ? 1 : H264FullFrame.PlaneCount;
        for (var plane = 0; plane < planes; plane++)
        {
            var geometry = H264FullNeighbours.GeometryOf(slice, plane, macroblock.Address);
            var samples = slice.Frame.Plane(H264FullNeighbours.FramePlane(slice, plane));
            var width = plane == 0 ? H264FullTables.MacroblockSize : slice.ChromaMacroblockWidth;
            var height = plane == 0 ? H264FullTables.MacroblockSize : slice.ChromaMacroblockHeight;
            for (var row = 0; row < height; row++)
            {
                var start = geometry.Base + (row * geometry.Step);
                macroblock.PulseCodeModulationSamples.AsSpan(source, width).CopyTo(samples.AsSpan(start, width));
                source += width;
            }
        }
    }

    /// <summary>Reconstructs a macroblock predicted block by block.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="eight">Whether the blocks are 8x8.</param>
    private static void ReconstructIntra(H264FullSlice slice, bool eight)
    {
        var count = eight ? H264FullPicture.QuartersPerMacroblock : H264FullPicture.BlocksPerMacroblock;
        for (var plane = 0; plane < slice.LumaLikePlanes; plane++)
        {
            for (var index = 0; index < count; index++)
            {
                ReconstructIntraBlock(slice, plane, index, eight);
            }
        }

        ReconstructIntraChroma(slice);
    }

    /// <summary>Predicts one 4x4 or 8x8 block of a macroblock and adds its residual.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <param name="index">The index of the block in coding order.</param>
    /// <param name="eight">Whether the blocks are 8x8.</param>
    private static void ReconstructIntraBlock(H264FullSlice slice, int plane, int index, bool eight)
    {
        var size = eight ? H264FullTables.BigBlockSize : H264FullTables.BlockSize;
        var x = eight ? (index & 1) * size : H264Tables.BlockColumn[index] * size;
        var y = eight ? (index >> 1) * size : H264Tables.BlockRow[index] * size;
        var raster = ((y >> 2) * H264FullTables.BlocksAcross) + (x >> 2);
        var mode = slice.Picture.IntraModes[(slice.Macroblock.Address * H264FullPicture.BlocksPerMacroblock) + raster];
        H264FullIntraEdges.Gather(slice, slice.Work.Edge, new(plane, x, y, size, size, size));
        H264FullIntraPredictor.PredictBlock(slice, slice.Work.Edge, plane, x, y, size, mode);
        if (eight)
        {
            H264FullResidual.AddIntraBlock8x8(slice, plane, index, mode);
        }
        else if (slice.Macroblock.Kind == H264FullKind.SwitchingIntra)
        {
            H264FullSwitching.Luma4x4(slice, raster);
        }
        else
        {
            H264FullResidual.AddIntraBlock4x4(slice, plane, raster, mode);
        }
    }

    /// <summary>Reconstructs an Intra16x16 macroblock.</summary>
    /// <param name="slice">The slice.</param>
    private static void ReconstructIntra16x16(H264FullSlice slice)
    {
        var work = slice.Work;
        for (var plane = 0; plane < slice.LumaLikePlanes; plane++)
        {
            H264FullIntraEdges.Gather(slice, work.Edge, new(plane, 0, 0, H264FullTables.MacroblockSize, H264FullTables.MacroblockSize, 0));
            H264FullIntraPredictor.PredictWhole(slice, work.Edge, plane, slice.Macroblock.Intra16x16Mode);
            H264FullResidual.AddPlane(slice, plane);
        }

        ReconstructIntraChroma(slice);
    }

    /// <summary>Predicts the chroma of an intra macroblock that has subsampled chroma, and adds its residual.</summary>
    /// <param name="slice">The slice.</param>
    private static void ReconstructIntraChroma(H264FullSlice slice)
    {
        if (slice.ChromaArrayType is not (1 or Twice))
        {
            return;
        }

        var work = slice.Work;
        for (var plane = 1; plane < H264FullFrame.PlaneCount; plane++)
        {
            H264FullIntraEdges.Gather(slice, work.Edge, new(plane, 0, 0, slice.ChromaMacroblockWidth, slice.ChromaMacroblockHeight, 0));
            H264FullIntraPredictor.PredictChroma(slice, work.Edge, plane, slice.Macroblock.ChromaMode);
        }

        if (slice.Macroblock.Kind == H264FullKind.SwitchingIntra)
        {
            H264FullSwitching.Chroma(slice);
            return;
        }

        H264FullResidual.AddChroma(slice);
    }

    /// <summary>Reconstructs an inter macroblock: predicts it from the reference pictures and adds the residual.</summary>
    /// <param name="slice">The slice.</param>
    private static void ReconstructInter(H264FullSlice slice)
    {
        H264FullInter.Predict(slice);
        var macroblock = slice.Macroblock;
        if (slice.Header.SliceType == H264SliceHeader.SwitchingPredicted)
        {
            for (var block = 0; block < H264FullPicture.BlocksPerMacroblock; block++)
            {
                H264FullSwitching.Luma4x4(slice, block);
            }

            H264FullSwitching.Chroma(slice);
            return;
        }

        if (macroblock.Kind == H264FullKind.Skip)
        {
            return;
        }

        for (var plane = 0; plane < slice.LumaLikePlanes; plane++)
        {
            H264FullResidual.AddPlane(slice, plane);
        }

        if (slice.ChromaArrayType is 1 or Twice)
        {
            H264FullResidual.AddChroma(slice);
        }
    }
}
