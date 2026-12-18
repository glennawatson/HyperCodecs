// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Turns a parsed macroblock into samples and records what later macroblocks and pictures need to know about it.</summary>
internal static class Mpeg4MacroblockOutput
{
    /// <summary>Forms the samples of the macroblock that has been parsed.</summary>
    /// <param name="context">The picture state, whose macroblock has had its syntax and blocks read.</param>
    internal static void Complete(Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        var samples = context.Current.Samples;
        var coded = Mpeg4MacroblockTexture.Dequantise(context);
        if (macroblock.IsIntra)
        {
            Mpeg4Reconstruction.WriteIntra(samples, context.Column, context.Row, macroblock.InterlacedTransform, macroblock.Blocks);
        }
        else
        {
            Predict(context);
            if (coded != 0)
            {
                Mpeg4Reconstruction.AddResidual(samples, context.Column, context.Row, macroblock.InterlacedTransform, macroblock.Blocks, coded);
            }
        }

        Record(context);
    }

    /// <summary>Stores the motion, the type and the quantiser of the macroblock for the macroblocks and pictures that follow.</summary>
    /// <param name="context">The picture state.</param>
    internal static void Record(Mpeg4PictureContext context)
    {
        if (context.IsBidirectional)
        {
            return;
        }

        var macroblock = context.Macroblock;
        context.Intra.SetQuantiser(context.Column, context.Row, context.Quantiser);
        if (!macroblock.IsIntra)
        {
            context.Intra.ClearMacroblock(context.Column, context.Row);
        }

        context.Current.Flags[context.Current.MacroblockIndex(context.Column, context.Row)] = (byte)StoreMotion(context);
    }

    /// <summary>Writes the vector of one luminance block.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The luminance block number.</param>
    /// <param name="vector">The vector.</param>
    internal static void StoreBlock(Mpeg4PictureContext context, int block, Mpeg4Vector vector)
    {
        var picture = context.Current;
        var blockColumn = (context.Column * Mpeg4Constants.LuminanceBlocksAcross) + (block & 1);
        var blockRow = (context.Row * Mpeg4Constants.LuminanceBlocksAcross) + (block >> 1);
        var index = picture.BlockIndex(blockColumn, blockRow);
        picture.VectorX[index] = vector.X;
        picture.VectorY[index] = vector.Y;
    }

    /// <summary>Writes the vectors of the macroblock into the picture's tables.</summary>
    /// <param name="context">The picture state.</param>
    /// <returns>The flags that describe the macroblock.</returns>
    private static Mpeg4MacroblockFlags StoreMotion(Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        if (macroblock.IsIntra)
        {
            StoreAll(context, default);
            return Mpeg4MacroblockFlags.Intra;
        }

        if (macroblock.PredictionType == Mpeg4PredictionType.FourVectors)
        {
            for (var block = 0; block < Mpeg4Constants.LuminanceBlocks; block++)
            {
                StoreBlock(context, block, macroblock.Vectors[block]);
            }

            return Mpeg4MacroblockFlags.FourVectors;
        }

        if (macroblock.PredictionType == Mpeg4PredictionType.Field)
        {
            return StoreField(context);
        }

        StoreAll(context, macroblock.Vectors[0]);
        return macroblock.IsSkipped && macroblock.PredictionType == Mpeg4PredictionType.Frame ? Mpeg4MacroblockFlags.Skipped : Mpeg4MacroblockFlags.None;
    }

    /// <summary>Writes the vectors of a field predicted macroblock.</summary>
    /// <param name="context">The picture state.</param>
    /// <returns>The flags that describe the macroblock.</returns>
    private static Mpeg4MacroblockFlags StoreField(Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        var picture = context.Current;
        var index = picture.MacroblockIndex(context.Column, context.Row) * Mpeg4Constants.Fields;
        for (var field = 0; field < Mpeg4Constants.Fields; field++)
        {
            picture.FieldVectorX[index + field] = macroblock.Vectors[field].X;
            picture.FieldVectorY[index + field] = macroblock.Vectors[field].Y;
            picture.FieldSelect[index + field] = macroblock.FieldSelect[field];
        }

        var sumX = macroblock.Vectors[0].X + macroblock.Vectors[1].X;
        var sumY = macroblock.Vectors[0].Y + macroblock.Vectors[1].Y;
        StoreAll(context, new((sumX >> 1) | (sumX & 1), sumY));
        return Mpeg4MacroblockFlags.Field;
    }

    /// <summary>Writes one vector to the four luminance blocks of the macroblock.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="vector">The vector.</param>
    private static void StoreAll(Mpeg4PictureContext context, Mpeg4Vector vector)
    {
        for (var block = 0; block < Mpeg4Constants.LuminanceBlocks; block++)
        {
            StoreBlock(context, block, vector);
        }
    }

    /// <summary>Forms the motion compensated prediction of an inter macroblock.</summary>
    /// <param name="context">The picture state.</param>
    private static void Predict(Mpeg4PictureContext context)
    {
        var macroblock = context.Macroblock;
        if (macroblock.PredictionType == Mpeg4PredictionType.GlobalMotion)
        {
            context.Global.Predict(context.RequiredLast.Samples, context.Current.Samples, context.Column, context.Row);
            return;
        }

        if (!context.IsBidirectional)
        {
            PredictDirection(context, context.RequiredLast, 0, context.ForwardAveraging);
            return;
        }

        if (macroblock.UsesForward)
        {
            PredictDirection(context, context.RequiredLast, 0, Mpeg4Averaging.Put);
        }

        if (macroblock.UsesBackward)
        {
            PredictDirection(context, context.RequiredNext, 1, macroblock.UsesForward ? Mpeg4Averaging.Average : Mpeg4Averaging.Put);
        }
    }

    /// <summary>Predicts a macroblock from one reference picture.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="reference">The reference picture.</param>
    /// <param name="direction">0 for forward, 1 for backward.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    private static void PredictDirection(Mpeg4PictureContext context, Mpeg4Picture reference, int direction, Mpeg4Averaging averaging)
    {
        var macroblock = context.Macroblock;
        var vectors = macroblock.Vectors.AsSpan(direction * Mpeg4Constants.VectorsPerMacroblock, Mpeg4Constants.VectorsPerMacroblock);
        var samples = context.Current.Samples;
        if (macroblock.PredictionType == Mpeg4PredictionType.FourVectors)
        {
            context.Prediction.PredictFourVectors(reference.Samples, samples, context.Column, context.Row, vectors, averaging);
        }
        else if (macroblock.PredictionType == Mpeg4PredictionType.Field)
        {
            var sources = macroblock.FieldSelect.AsSpan(direction * Mpeg4Constants.Fields, Mpeg4Constants.Fields);
            context.Prediction.PredictFields(reference.Samples, samples, context.Column, context.Row, vectors, sources, averaging);
        }
        else
        {
            context.Prediction.PredictFrame(reference.Samples, samples, context.Column, context.Row, vectors[0], averaging);
        }
    }
}
