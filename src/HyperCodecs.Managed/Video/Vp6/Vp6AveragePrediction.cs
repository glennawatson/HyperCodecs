// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Predicts each block's first coefficient from its left and above neighbours (section 14).</summary>
/// <remarks>
/// A neighbour counts only if it predicted from the same reference picture. With none, the last first coefficient of the same
/// plane and reference is used. The sum is kept as a wrapping 16-bit value, then dequantized.
/// </remarks>
internal static class Vp6AveragePrediction
{
    /// <summary>The value the chroma "intra" predictions start each picture with.</summary>
    private const short ChromaIntraStart = 128;

    /// <summary>The first above-neighbour slot of the second luma block column.</summary>
    private const int SecondLumaSlot = 2;

    /// <summary>The above-neighbour slots before the Cb slots, per macroblock column.</summary>
    private const int ChromaBlueSlotScale = 2;

    /// <summary>The above-neighbour slots before the Cb slots, beyond the per-column ones.</summary>
    private const int ChromaBlueSlotStart = 3;

    /// <summary>The above-neighbour slots before the Cr slots, per macroblock column.</summary>
    private const int ChromaRedSlotScale = 3;

    /// <summary>The above-neighbour slots before the Cr slots, beyond the per-column ones.</summary>
    private const int ChromaRedSlotStart = 5;

    /// <summary>The Cr plane.</summary>
    private const int ChromaRedPlane = 2;

    /// <summary>The above-neighbour slots each macroblock covers in each luma slot pair.</summary>
    private const int LumaSlotsPerMacroblock = 2;

    /// <summary>The count when both neighbours are usable.</summary>
    private const int BothNeighbours = 2;

    /// <summary>Clears the neighbour state at the start of a picture.</summary>
    /// <param name="stream">The stream.</param>
    internal static void StartPicture(Vp6Stream stream)
    {
        stream.LastValue.AsSpan().Clear();
        stream.LastValue[Vp6Stream.PredictionReferences + (int)Vp6Reference.Current] = ChromaIntraStart;
        stream.LastValue[(ChromaRedPlane * Vp6Stream.PredictionReferences) + (int)Vp6Reference.Current] = ChromaIntraStart;
        stream.AboveReference.AsSpan().Fill((byte)Vp6Reference.None);
        stream.AboveValue.AsSpan().Clear();
        stream.AboveNonZero.AsSpan().Clear();
    }

    /// <summary>Clears the left neighbours and points the above slots at the first macroblock of a row.</summary>
    /// <param name="stream">The stream.</param>
    internal static void StartRow(Vp6Stream stream)
    {
        stream.LeftReference.AsSpan().Fill((byte)Vp6Reference.None);
        stream.LeftValue.AsSpan().Clear();
        stream.LeftNonZero.AsSpan().Clear();
        var slots = stream.AboveSlot;
        slots[0] = 1;
        slots[1] = SecondLumaSlot;
        slots[2] = 1;
        slots[3] = SecondLumaSlot;
        slots[Vp6Geometry.ChromaBlueBlock] = (ChromaBlueSlotScale * stream.Columns) + ChromaBlueSlotStart;
        slots[Vp6Geometry.ChromaRedBlock] = (ChromaRedSlotScale * stream.Columns) + ChromaRedSlotStart;
    }

    /// <summary>Moves the above slots to the next macroblock.</summary>
    /// <param name="stream">The stream.</param>
    internal static void NextMacroblock(Vp6Stream stream)
    {
        var slots = stream.AboveSlot;
        for (var block = 0; block < Vp6Geometry.LumaBlocks; block++)
        {
            slots[block] += LumaSlotsPerMacroblock;
        }

        slots[Vp6Geometry.ChromaBlueBlock]++;
        slots[Vp6Geometry.ChromaRedBlock]++;
    }

    /// <summary>Adds the predicted first coefficient to each block and dequantizes it.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="reference">The reference picture the macroblock predicts from.</param>
    internal static void Add(Vp6Stream stream, Vp6Reference reference)
    {
        var referenceIndex = (byte)reference;
        for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
        {
            var aboveSlot = stream.AboveSlot[block];
            var leftSlot = Vp6Geometry.BlockLeftSlot[block];
            var count = 0;
            var prediction = 0;
            if (stream.LeftReference[leftSlot] == referenceIndex)
            {
                prediction += stream.LeftValue[leftSlot];
                count++;
            }

            if (stream.AboveReference[aboveSlot] == referenceIndex)
            {
                prediction += stream.AboveValue[aboveSlot];
                count++;
            }

            var lastSlot = (Vp6Geometry.BlockPlane[block] * Vp6Stream.PredictionReferences) + referenceIndex;
            if (count == 0)
            {
                prediction = stream.LastValue[lastSlot];
            }
            else if (count == BothNeighbours)
            {
                prediction /= BothNeighbours;
            }

            var first = block * Vp6Tables.BlockSize;
            var value = unchecked((short)(stream.Coefficients[first] + prediction));
            stream.LastValue[lastSlot] = value;
            stream.AboveValue[aboveSlot] = value;
            stream.AboveReference[aboveSlot] = referenceIndex;
            stream.LeftValue[leftSlot] = value;
            stream.LeftReference[leftSlot] = referenceIndex;
            stream.Coefficients[first] = unchecked((short)(value * stream.FirstFactor));
        }
    }
}
