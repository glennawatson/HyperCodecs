// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Reads a coding unit (7.3.8.5): its prediction mode, partitioning and prediction parameters, then its residual.</summary>
internal static class H265CodingUnits
{
    /// <summary>The smallest coding block that may be divided into four intra blocks of 4x4.</summary>
    private const int MinimumIntraSplitLog2 = 3;

    /// <summary>The context increment of the third bin of part_mode.</summary>
    private const int PartModeThirdBin = 2;

    /// <summary>The context increment of the bin of part_mode that tells whether an asymmetric partition follows.</summary>
    private const int PartModeAsymmetricMotionPartitionBin = 3;

    /// <summary>The luma prediction blocks of a coding unit divided into four.</summary>
    private const int NxNParts = 4;

    /// <summary>The largest value of the most probable mode index.</summary>
    private const int MostProbableModeIndexMaximum = 2;

    /// <summary>The bits of the remaining intra mode.</summary>
    private const int RemainingModeBits = 5;

    /// <summary>The bits of intra_chroma_pred_mode when it is not derived from luma.</summary>
    private const int ChromaModeBits = 2;

    /// <summary>Reads a coding unit.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="originX">The column of the unit's top-left luma sample.</param>
    /// <param name="originY">The row of the unit's top-left luma sample.</param>
    /// <param name="log2CodingBlockSize">The base 2 logarithm of the unit's side.</param>
    /// <param name="depth">The quadtree depth.</param>
    internal static void Decode(ref CabacEngine engine, H265SliceContext context, int originX, int originY, int log2CodingBlockSize, int depth)
    {
        var bypass = context.PictureParameterSet.Flags.TransformQuantizationBypass && engine.DecodeDecision(H265CabacContexts.TransformQuantizationBypass) == 1;
        var skip = context.Header.SliceType != H265SliceType.I && ReadSkipFlag(ref engine, context, originX, originY);
        var intra = !skip && (context.Header.SliceType == H265SliceType.I || engine.DecodeDecision(H265CabacContexts.IntraInterPredictionMode) == 1);
        var partMode = skip ? H265PartMode.Part2Nx2N : ReadPartMode(ref engine, context, intra, log2CodingBlockSize);
        context.QuantiserLuma = H265QuantizationGroup.Combine(context);
        var unit = new H265CodingUnit(originX, originY, log2CodingBlockSize, intra, partMode, bypass, MaximumTransformTreeDepth(context, intra, partMode));
        H265CodingGrid.Mark(context, unit, depth, skip);
        if (skip)
        {
            H265InterUnits.DecodeSkip(ref engine, context, unit);
        }
        else if (DecodePredictionAndResidualFlag(ref engine, context, unit))
        {
            H265TransformTree.Decode(ref engine, context, unit);
        }

        H265CodingGrid.Finish(context, unit);
    }

    /// <summary>Reads everything of a coding unit between its prediction mode and its transform tree.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="unit">The coding unit.</param>
    /// <returns><see langword="true"/> when a transform tree follows.</returns>
    private static bool DecodePredictionAndResidualFlag(ref CabacEngine engine, H265SliceContext context, H265CodingUnit unit) =>
        unit.Intra ? !ReadIntraParameters(ref engine, context, unit) : H265InterUnits.Decode(ref engine, context, unit);

    /// <summary>Works out how deep the transform tree of a coding unit may go.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="intra">Whether the unit is intra predicted.</param>
    /// <param name="partMode">The partitioning.</param>
    /// <returns>The depth.</returns>
    private static int MaximumTransformTreeDepth(H265SliceContext context, bool intra, int partMode)
    {
        if (!intra)
        {
            return context.SequenceParameterSet.Blocks.MaximumDepthInter;
        }

        return context.SequenceParameterSet.Blocks.MaximumDepthIntra + (partMode == H265PartMode.NxN ? 1 : 0);
    }

    /// <summary>Reads cu_skip_flag, whose context depends on whether the left and upper units were skipped.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="originX">The column of the unit.</param>
    /// <param name="originY">The row of the unit.</param>
    /// <returns>The flag.</returns>
    private static bool ReadSkipFlag(ref CabacEngine engine, H265SliceContext context, int originX, int originY)
    {
        var picture = context.Picture;
        var increment = 0;
        if (H265Availability.IsAvailable(context, originX, originY, originX - 1, originY) && (picture.Flags[picture.GridIndex(originX - 1, originY)] & H265Picture.SkipFlag) != 0)
        {
            increment++;
        }

        if (H265Availability.IsAvailable(context, originX, originY, originX, originY - 1) && (picture.Flags[picture.GridIndex(originX, originY - 1)] & H265Picture.SkipFlag) != 0)
        {
            increment++;
        }

        return engine.DecodeDecision(H265CabacContexts.CodingUnitSkip + increment) == 1;
    }

    /// <summary>Reads part_mode (Table 9-45).</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="intra">Whether the unit is intra predicted.</param>
    /// <param name="log2CodingBlockSize">The base 2 logarithm of the unit's side.</param>
    /// <returns>The partitioning.</returns>
    private static int ReadPartMode(ref CabacEngine engine, H265SliceContext context, bool intra, int log2CodingBlockSize)
    {
        var minimumCodingBlock = context.SequenceParameterSet.Blocks.MinimumCodingBlockLog2;
        if (intra)
        {
            if (log2CodingBlockSize != minimumCodingBlock)
            {
                return H265PartMode.Part2Nx2N;
            }

            return engine.DecodeDecision(H265CabacContexts.PartMode) == 1 ? H265PartMode.Part2Nx2N : H265PartMode.NxN;
        }

        if (engine.DecodeDecision(H265CabacContexts.PartMode) == 1)
        {
            return H265PartMode.Part2Nx2N;
        }

        return log2CodingBlockSize == minimumCodingBlock ? ReadMinimumSizePartMode(ref engine, log2CodingBlockSize) : ReadLargePartMode(ref engine, context);
    }

    /// <summary>Reads the rest of part_mode of an inter unit of the smallest size.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="log2CodingBlockSize">The base 2 logarithm of the unit's side.</param>
    /// <returns>The partitioning.</returns>
    private static int ReadMinimumSizePartMode(ref CabacEngine engine, int log2CodingBlockSize)
    {
        if (engine.DecodeDecision(H265CabacContexts.PartMode + 1) == 1)
        {
            return H265PartMode.Part2NxN;
        }

        if (log2CodingBlockSize == MinimumIntraSplitLog2)
        {
            return H265PartMode.PartNx2N;
        }

        return engine.DecodeDecision(H265CabacContexts.PartMode + PartModeThirdBin) == 1 ? H265PartMode.PartNx2N : H265PartMode.NxN;
    }

    /// <summary>Reads the rest of part_mode of an inter unit larger than the smallest size, where asymmetric partitions may occur.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <returns>The partitioning.</returns>
    private static int ReadLargePartMode(ref CabacEngine engine, H265SliceContext context)
    {
        var horizontal = engine.DecodeDecision(H265CabacContexts.PartMode + 1) == 1;
        if (!context.SequenceParameterSet.Tools.AsymmetricMotionPartitionEnabled)
        {
            return horizontal ? H265PartMode.Part2NxN : H265PartMode.PartNx2N;
        }

        if (engine.DecodeDecision(H265CabacContexts.PartMode + PartModeAsymmetricMotionPartitionBin) == 1)
        {
            return horizontal ? H265PartMode.Part2NxN : H265PartMode.PartNx2N;
        }

        var second = engine.DecodeBypass() == 1;
        if (horizontal)
        {
            return second ? H265PartMode.Part2NxnD : H265PartMode.Part2NxnU;
        }

        return second ? H265PartMode.PartnRx2N : H265PartMode.PartnLx2N;
    }

    /// <summary>Reads the intra prediction modes of a unit, or its pulse code modulation samples.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="unit">The coding unit.</param>
    /// <returns><see langword="true"/> when the unit holds PCM samples, so that no transform tree follows.</returns>
    private static bool ReadIntraParameters(ref CabacEngine engine, H265SliceContext context, H265CodingUnit unit)
    {
        if (H265Pcm.IsAllowed(context, unit) && engine.DecodeTerminate() == 1)
        {
            H265Pcm.Read(ref engine, context, unit);
            return true;
        }

        var parts = unit.PartMode == H265PartMode.NxN ? NxNParts : 1;
        var size = 1 << unit.Log2Size;
        var step = parts == 1 ? size : size >> 1;
        Span<bool> mostProbableModeFlags = stackalloc bool[NxNParts];
        for (var index = 0; index < parts; index++)
        {
            mostProbableModeFlags[index] = engine.DecodeDecision(H265CabacContexts.PreviousIntraLumaPrediction) == 1;
        }

        for (var outerIndex = 0; outerIndex < parts; outerIndex++)
        {
            var x = unit.X + ((outerIndex & 1) * step);
            var y = unit.Y + ((outerIndex >> 1) * step);
            var value = mostProbableModeFlags[outerIndex] ? H265Bins.ReadTruncatedUnaryBypass(ref engine, MostProbableModeIndexMaximum) : H265Bins.ReadBypass(ref engine, RemainingModeBits);
            var mode = H265IntraModes.DeriveLuma(context, x, y, mostProbableModeFlags[outerIndex], value);
            H265CodingGrid.SetIntraMode(context, x, y, step, mode);
        }

        ReadChromaModes(ref engine, context, unit, parts, step);
        return false;
    }

    /// <summary>Reads the intra chroma prediction modes and derives the chroma modes.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="unit">The coding unit.</param>
    /// <param name="parts">The number of luma prediction blocks.</param>
    /// <param name="step">The side of a luma prediction block.</param>
    private static void ReadChromaModes(ref CabacEngine engine, H265SliceContext context, H265CodingUnit unit, int parts, int step)
    {
        var chromaType = context.SequenceParameterSet.ChromaArrayType;
        if (chromaType == ChromaSampling.Monochrome)
        {
            return;
        }

        var count = chromaType == ChromaSampling.Yuv444 ? parts : 1;
        var picture = context.Picture;
        for (var index = 0; index < count; index++)
        {
            var syntax = H265IntraModes.DerivedFromLuma;
            if (engine.DecodeDecision(H265CabacContexts.IntraChromaPredictionMode) == 1)
            {
                syntax = H265Bins.ReadBypass(ref engine, ChromaModeBits);
            }

            var luma = picture.IntraMode[picture.GridIndex(unit.X + ((index & 1) * step), unit.Y + ((index >> 1) * step))];
            context.ChromaModes[index] = H265IntraModes.DeriveChroma(chromaType, syntax, luma);
        }
    }
}
