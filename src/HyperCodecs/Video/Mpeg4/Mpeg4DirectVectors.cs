// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Derives the vectors of a direct mode macroblock from the vectors of the co-located macroblock of the next anchor picture (ISO/IEC 14496-2 section 7.6.7).</summary>
internal static class Mpeg4DirectVectors
{
    /// <summary>The size of the range of vector components whose scaling the reference decoder caches.</summary>
    private const int CachedRange = 64;

    /// <summary>The offset of the cached range from zero.</summary>
    private const int CachedBias = CachedRange / 2;

    /// <summary>Sets the vectors of the macroblock being decoded.</summary>
    /// <param name="context">The picture state; its next picture is the anchor the vectors scale from.</param>
    /// <param name="deltaX">The coded horizontal correction.</param>
    /// <param name="deltaY">The coded vertical correction.</param>
    internal static void Derive(Mpeg4PictureContext context, int deltaX, int deltaY)
    {
        var macroblock = context.Macroblock;
        var anchor = context.RequiredNext;
        var index = anchor.MacroblockIndex(context.Column, context.Row);
        var flags = (Mpeg4MacroblockFlags)anchor.Flags[index];
        if ((flags & Mpeg4MacroblockFlags.FourVectors) != 0)
        {
            macroblock.PredictionType = Mpeg4PredictionType.FourVectors;
            for (var block = 0; block < Mpeg4Constants.LuminanceBlocks; block++)
            {
                DeriveBlock(context, anchor, block, deltaX, deltaY);
            }

            return;
        }

        if ((flags & Mpeg4MacroblockFlags.Field) != 0)
        {
            macroblock.PredictionType = Mpeg4PredictionType.Field;
            for (var field = 0; field < Mpeg4Constants.Fields; field++)
            {
                DeriveField(context, anchor, index, field, deltaX, deltaY);
            }

            return;
        }

        DeriveBlock(context, anchor, 0, deltaX, deltaY);
        for (var block = 1; block < Mpeg4Constants.VectorsPerMacroblock; block++)
        {
            macroblock.Vectors[block] = macroblock.Vectors[0];
            macroblock.Vectors[Mpeg4Constants.VectorsPerMacroblock + block] = macroblock.Vectors[Mpeg4Constants.VectorsPerMacroblock];
        }

        macroblock.PredictionType = context.Layer.QuarterPixel ? Mpeg4PredictionType.FourVectors : Mpeg4PredictionType.Frame;
    }

    /// <summary>Scales the vector of one luminance block of the anchor.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="anchor">The anchor picture.</param>
    /// <param name="block">The luminance block number.</param>
    /// <param name="deltaX">The coded horizontal correction.</param>
    /// <param name="deltaY">The coded vertical correction.</param>
    private static void DeriveBlock(Mpeg4PictureContext context, Mpeg4Picture anchor, int block, int deltaX, int deltaY)
    {
        var index = anchor.BlockIndex((context.Column * Mpeg4Constants.LuminanceBlocksAcross) + (block & 1), (context.Row * Mpeg4Constants.LuminanceBlocksAcross) + (block >> 1));
        var anchorX = anchor.VectorX[index];
        var anchorY = anchor.VectorY[index];
        var forwardX = (ScaleForward(context, anchorX) + deltaX);
        var forwardY = (ScaleForward(context, anchorY) + deltaY);
        var macroblock = context.Macroblock;
        macroblock.Vectors[block] = new(forwardX, forwardY);
        macroblock.Vectors[Mpeg4Constants.VectorsPerMacroblock + block] = new(
            deltaX != 0 ? forwardX - anchorX : ScaleBackward(context, anchorX),
            deltaY != 0 ? forwardY - anchorY : ScaleBackward(context, anchorY));
    }

    /// <summary>Scales the vectors of one field of the anchor.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="anchor">The anchor picture.</param>
    /// <param name="index">The macroblock index.</param>
    /// <param name="field">The field.</param>
    /// <param name="deltaX">The coded horizontal correction.</param>
    /// <param name="deltaY">The coded vertical correction.</param>
    private static void DeriveField(Mpeg4PictureContext context, Mpeg4Picture anchor, int index, int field, int deltaX, int deltaY)
    {
        var macroblock = context.Macroblock;
        var select = anchor.FieldSelect[(index * Mpeg4Constants.Fields) + field];
        macroblock.FieldSelect[field] = select;
        macroblock.FieldSelect[Mpeg4Constants.Fields + field] = (byte)field;
        var top = context.Header.TopFieldFirst;
        var anchorTime = (ushort)(top ? context.AnchorFieldTime - select + field : context.AnchorFieldTime + select - field);
        var bidirectionalTime = (ushort)(top ? context.BidirectionalFieldTime - select + field : context.BidirectionalFieldTime + select - field);
        var anchorX = anchor.FieldVectorX[(index * Mpeg4Constants.Fields) + field];
        var anchorY = anchor.FieldVectorY[(index * Mpeg4Constants.Fields) + field];
        var forwardX = (anchorX * bidirectionalTime / anchorTime) + deltaX;
        var forwardY = (anchorY * bidirectionalTime / anchorTime) + deltaY;
        macroblock.Vectors[field] = new(forwardX, forwardY);
        macroblock.Vectors[Mpeg4Constants.VectorsPerMacroblock + field] = new(
            deltaX != 0 ? forwardX - anchorX : anchorX * (bidirectionalTime - anchorTime) / anchorTime,
            deltaY != 0 ? forwardY - anchorY : anchorY * (bidirectionalTime - anchorTime) / anchorTime);
    }

    /// <summary>Scales an anchor vector component to the forward direction.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="component">The anchor vector component.</param>
    /// <returns>The scaled component.</returns>
    private static int ScaleForward(Mpeg4PictureContext context, int component)
    {
        var inRange = (uint)(component + CachedBias) < CachedRange;
        var anchorTime = inRange ? context.AnchorTime : (ushort)context.AnchorTime;
        var bidirectionalTime = inRange ? context.BidirectionalTime : (ushort)context.BidirectionalTime;
        return component * bidirectionalTime / anchorTime;
    }

    /// <summary>Scales an anchor vector component to the backward direction.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="component">The anchor vector component.</param>
    /// <returns>The scaled component.</returns>
    private static int ScaleBackward(Mpeg4PictureContext context, int component)
    {
        var inRange = (uint)(component + CachedBias) < CachedRange;
        var anchorTime = inRange ? context.AnchorTime : (ushort)context.AnchorTime;
        var bidirectionalTime = inRange ? context.BidirectionalTime : (ushort)context.BidirectionalTime;
        return component * (bidirectionalTime - anchorTime) / anchorTime;
    }
}
