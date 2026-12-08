// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Reads the coding mode and motion vectors of one inter macroblock (sections 10 and 11).</summary>
internal static class Vp6VectorReader
{
    /// <summary>The number of macroblock positions searched for nearby vectors.</summary>
    private const int SearchPositions = 12;

    /// <summary>The mode context when two nearby vectors were found.</summary>
    private const int TwoFound = 0;

    /// <summary>The search position below which the nearest vector is the base of a coded delta.</summary>
    private const int DeltaBaseLimit = 2;

    /// <summary>The bits of each block's mode in a four-vector macroblock.</summary>
    private const int BlockModeBits = 2;

    /// <summary>The bit set in a long vector magnitude when bit 3 is implied rather than coded.</summary>
    private const int ImpliedBit = 8;

    /// <summary>The long vector magnitude bits above bit 3.</summary>
    private const int HighBits = 0xF0;

    /// <summary>The long vector magnitude bit read last.</summary>
    private const int LastBit = 3;

    /// <summary>The shift of the four-vector chroma average.</summary>
    private const int AverageShift = 2;

    /// <summary>The rounding of the four-vector chroma average.</summary>
    private const int AverageRounding = 2;

    /// <summary>The index of the y part of a vector.</summary>
    private const int YPart = 1;

    /// <summary>Reads the mode and vectors and fills each block's vector.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="column">The macroblock column.</param>
    /// <returns>The mode.</returns>
    internal static Vp6Mode Read(ref Vp6RangeDecoder decoder, Vp6Stream stream, int row, int column)
    {
        var context = FindNearby(stream, row, column, Vp6Reference.Previous);
        var mode = ReadMode(ref decoder, stream.Model, stream.LastMode, context);
        stream.LastMode = mode;
        var macroblock = (row * stream.Columns) + column;
        stream.Modes[macroblock] = (byte)mode;
        if (mode == Vp6Mode.InterFourVectors)
        {
            ReadFourVectors(ref decoder, stream, macroblock);
            return mode;
        }

        if (mode is Vp6Mode.GoldenDelta or Vp6Mode.GoldenNearest or Vp6Mode.GoldenNear)
        {
            _ = FindNearby(stream, row, column, Vp6Reference.Golden);
        }

        var vectorX = 0;
        var vectorY = 0;
        switch (mode)
        {
            case Vp6Mode.InterNearest or Vp6Mode.GoldenNearest:
            {
                vectorX = stream.Candidates[0];
                vectorY = stream.Candidates[YPart];
                break;
            }

            case Vp6Mode.InterNear or Vp6Mode.GoldenNear:
            {
                vectorX = stream.Candidates[Vp6Geometry.VectorParts];
                vectorY = stream.Candidates[Vp6Geometry.VectorParts + YPart];
                break;
            }

            case Vp6Mode.InterDelta or Vp6Mode.GoldenDelta:
            {
                ReadDelta(ref decoder, stream, out vectorX, out vectorY);
                break;
            }

            default:
            {
                break;
            }
        }

        stream.Vectors[macroblock * Vp6Geometry.VectorParts] = (short)vectorX;
        stream.Vectors[(macroblock * Vp6Geometry.VectorParts) + YPart] = (short)vectorY;
        for (var block = 0; block < Vp6Geometry.BlocksPerMacroblock; block++)
        {
            stream.BlockVectors[block * Vp6Geometry.VectorParts] = (short)vectorX;
            stream.BlockVectors[(block * Vp6Geometry.VectorParts) + YPart] = (short)vectorY;
        }

        return mode;
    }

    /// <summary>Searches the decoded macroblocks nearby for up to two distinct nonzero vectors that use a reference.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="reference">The reference picture.</param>
    /// <returns>The mode context: 0 when two were found, 1 when none, 2 when one.</returns>
    private static int FindNearby(Vp6Stream stream, int row, int column, Vp6Reference reference)
    {
        var candidates = stream.Candidates;
        candidates.AsSpan().Clear();
        var found = 0;
        var offsets = Vp6Tables.NearbyMacroblockOffsets;
        for (var position = 0; position < SearchPositions; position++)
        {
            var macroblock = NearbyMacroblock(stream, row + offsets[(position * Vp6Geometry.VectorParts) + 1], column + offsets[position * Vp6Geometry.VectorParts], reference);
            if (macroblock < 0)
            {
                continue;
            }

            var vectorX = stream.Vectors[macroblock * Vp6Geometry.VectorParts];
            var vectorY = stream.Vectors[(macroblock * Vp6Geometry.VectorParts) + YPart];
            if ((vectorX == candidates[0] && vectorY == candidates[YPart]) || (vectorX == 0 && vectorY == 0))
            {
                continue;
            }

            candidates[found * Vp6Geometry.VectorParts] = vectorX;
            candidates[(found * Vp6Geometry.VectorParts) + YPart] = vectorY;
            if (found == 1)
            {
                return TwoFound;
            }

            found = 1;
            stream.CandidatePosition = position;
        }

        return found + 1;
    }

    /// <summary>Finds a macroblock inside the picture that predicts from a reference.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="reference">The reference picture.</param>
    /// <returns>The macroblock index, or -1 when it lies outside the picture or uses another reference.</returns>
    private static int NearbyMacroblock(Vp6Stream stream, int row, int column, Vp6Reference reference)
    {
        if (column < 0 || column >= stream.Columns || row < 0 || row >= stream.Rows)
        {
            return -1;
        }

        var macroblock = (row * stream.Columns) + column;
        return Vp6Tables.ModeReference[stream.Modes[macroblock]] == (byte)reference ? macroblock : -1;
    }

    /// <summary>Reads a mode, given the previous macroblock's mode.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="previous">The previous macroblock's mode.</param>
    /// <param name="context">The nearby vector context.</param>
    /// <returns>The mode.</returns>
    private static Vp6Mode ReadMode(ref Vp6RangeDecoder decoder, Vp6Model model, Vp6Mode previous, int context)
    {
        var probabilities = model.ModeProbabilities.AsSpan(
            ((context * Vp6Tables.ModeCount) + (int)previous) * Vp6Tables.ModeProbabilityCount,
            Vp6Tables.ModeProbabilityCount);
        return decoder.Read(probabilities[0]) ? previous : (Vp6Mode)decoder.ReadTree(Vp6Tables.ModeTree, probabilities);
    }

    /// <summary>Reads the four luma block vectors and derives the chroma vector.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="macroblock">The macroblock index.</param>
    private static void ReadFourVectors(ref Vp6RangeDecoder decoder, Vp6Stream stream, int macroblock)
    {
        Span<int> blockModes = stackalloc int[Vp6Geometry.LumaBlocks];
        for (var block = 0; block < Vp6Geometry.LumaBlocks; block++)
        {
            var coded = decoder.ReadLiteral(BlockModeBits);
            blockModes[block] = coded == 0 ? (int)Vp6Mode.InterNoVector : coded + 1;
        }

        var vectors = stream.BlockVectors;
        var sumX = 0;
        var sumY = 0;
        for (var block = 0; block < Vp6Geometry.LumaBlocks; block++)
        {
            var vectorX = 0;
            var vectorY = 0;
            switch ((Vp6Mode)blockModes[block])
            {
                case Vp6Mode.InterDelta:
                {
                    ReadDelta(ref decoder, stream, out vectorX, out vectorY);
                    break;
                }

                case Vp6Mode.InterNearest:
                {
                    vectorX = stream.Candidates[0];
                    vectorY = stream.Candidates[YPart];
                    break;
                }

                case Vp6Mode.InterNear:
                {
                    vectorX = stream.Candidates[Vp6Geometry.VectorParts];
                    vectorY = stream.Candidates[Vp6Geometry.VectorParts + YPart];
                    break;
                }

                default:
                {
                    break;
                }
            }

            vectors[block * Vp6Geometry.VectorParts] = (short)vectorX;
            vectors[(block * Vp6Geometry.VectorParts) + YPart] = (short)vectorY;

            // The reference decoder sums in 16 bits.
            sumX = unchecked((short)(sumX + (short)vectorX));
            sumY = unchecked((short)(sumY + (short)vectorY));
        }

        const int Last = (Vp6Geometry.LumaBlocks - 1) * Vp6Geometry.VectorParts;
        stream.Vectors[macroblock * Vp6Geometry.VectorParts] = vectors[Last];
        stream.Vectors[(macroblock * Vp6Geometry.VectorParts) + YPart] = vectors[Last + YPart];
        var chromaX = (short)RoundedQuarter(sumX);
        var chromaY = (short)RoundedQuarter(sumY);
        for (var block = Vp6Geometry.LumaBlocks; block < Vp6Geometry.BlocksPerMacroblock; block++)
        {
            vectors[block * Vp6Geometry.VectorParts] = chromaX;
            vectors[(block * Vp6Geometry.VectorParts) + YPart] = chromaY;
        }
    }

    /// <summary>Divides by four, rounding halves away from zero.</summary>
    /// <param name="sum">The sum of four vectors.</param>
    /// <returns>The average.</returns>
    private static int RoundedQuarter(int sum) =>
        sum > 0 ? (sum + AverageRounding) >> AverageShift : (sum + AverageRounding - 1) >> AverageShift;

    /// <summary>Reads a coded vector delta and adds it to its base.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="vectorX">Receives the horizontal vector.</param>
    /// <param name="vectorY">Receives the vertical vector.</param>
    private static void ReadDelta(ref Vp6RangeDecoder decoder, Vp6Stream stream, out int vectorX, out int vectorY)
    {
        vectorX = 0;
        vectorY = 0;
        if (stream.CandidatePosition < DeltaBaseLimit)
        {
            vectorX = stream.Candidates[0];
            vectorY = stream.Candidates[YPart];
        }

        vectorX += ReadComponent(ref decoder, stream.Model, 0);
        vectorY += ReadComponent(ref decoder, stream.Model, YPart);
    }

    /// <summary>Reads one vector delta component.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="component">0 for x, 1 for y.</param>
    /// <returns>The signed delta.</returns>
    private static int ReadComponent(ref Vp6RangeDecoder decoder, Vp6Model model, int component)
    {
        var delta = decoder.Read(model.ShortVector[component])
            ? ReadLong(ref decoder, model.LongVectorBits.AsSpan(component * Vp6Tables.LongVectorBitCount, Vp6Tables.LongVectorBitCount))
            : decoder.ReadTree(Vp6Tables.ShortVectorTree, model.ShortVectorTree.AsSpan(component * Vp6Tables.ShortVectorNodeCount, Vp6Tables.ShortVectorNodeCount));

        return delta != 0 && decoder.Read(model.VectorSign[component]) ? -delta : delta;
    }

    /// <summary>Reads a long vector magnitude bit by bit.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="probabilities">The eight bit probabilities.</param>
    /// <returns>The magnitude.</returns>
    private static int ReadLong(ref Vp6RangeDecoder decoder, ReadOnlySpan<byte> probabilities)
    {
        var delta = 0;
        foreach (var bit in Vp6Tables.LongVectorBitOrder)
        {
            if (decoder.Read(probabilities[bit]))
            {
                delta |= 1 << bit;
            }
        }

        if ((delta & HighBits) == 0)
        {
            return delta | ImpliedBit;
        }

        return decoder.Read(probabilities[LastBit]) ? delta | ImpliedBit : delta;
    }
}
