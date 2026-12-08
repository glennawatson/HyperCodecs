// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Writes the mode and vectors of a test inter macroblock, mirroring the decoder's nearby vector search.</summary>
internal static class Vp6TestVectorWriter
{
    /// <summary>The number of macroblock positions searched.</summary>
    private const int SearchPositions = 12;

    /// <summary>The search position below which the nearest vector is a delta's base.</summary>
    private const int DeltaBaseLimit = 2;

    /// <summary>The smallest magnitude written in the long form.</summary>
    private const int LongMagnitude = 8;

    /// <summary>The long magnitude bit read last, and only when a higher bit is set.</summary>
    private const int LastBit = 3;

    /// <summary>The long magnitude bits above bit 3.</summary>
    private const int HighBits = 0xF0;

    /// <summary>The bits of each block mode of a four-vector macroblock.</summary>
    private const int BlockModeBits = 2;

    /// <summary>The coded block mode that reads a delta.</summary>
    private const int DeltaBlock = 1;

    /// <summary>The coded block mode that uses the nearest vector.</summary>
    private const int NearestBlock = 2;

    /// <summary>The coded block mode that uses the near vector.</summary>
    private const int NearBlock = 3;

    /// <summary>Writes the mode and vectors and records them in the probe.</summary>
    /// <param name="stream">The mode stream.</param>
    /// <param name="probe">The decoder state the writer mirrors.</param>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="position">The macroblock row and column.</param>
    internal static void Write(Vp6TestBoolStream stream, Vp6Stream probe, Vp6TestMacroblock macroblock, Vp6TestPosition position)
    {
        var context = FindNearby(probe, position, Vp6Reference.Previous);
        var probabilities = probe.Model.ModeProbabilities.AsSpan(
            ((context * Vp6Tables.ModeCount) + (int)probe.LastMode) * Vp6Tables.ModeProbabilityCount,
            Vp6Tables.ModeProbabilityCount);
        var mode = macroblock.Mode;
        stream.Bool(mode == probe.LastMode, probabilities[0]);
        if (mode != probe.LastMode)
        {
            stream.Tree(Vp6Tables.ModeTree, probabilities, (int)mode);
        }

        probe.LastMode = mode;
        var index = (position.Row * probe.Columns) + position.Column;
        probe.Modes[index] = (byte)mode;
        var vector = mode == Vp6Mode.InterFourVectors ? WriteFourVectors(stream, probe, macroblock) : WriteVector(stream, probe, macroblock, position);
        probe.Vectors[index * Vp6Geometry.VectorParts] = (short)vector.DeltaX;
        probe.Vectors[(index * Vp6Geometry.VectorParts) + 1] = (short)vector.DeltaY;
    }

    /// <summary>Writes the vector of a one-vector macroblock.</summary>
    /// <param name="stream">The mode stream.</param>
    /// <param name="probe">The decoder state.</param>
    /// <param name="macroblock">The macroblock.</param>
    /// <param name="position">The macroblock row and column.</param>
    /// <returns>The macroblock's vector, carried in a block vector record.</returns>
    private static Vp6TestBlockVector WriteVector(Vp6TestBoolStream stream, Vp6Stream probe, Vp6TestMacroblock macroblock, Vp6TestPosition position)
    {
        var mode = macroblock.Mode;
        if (mode is Vp6Mode.GoldenDelta or Vp6Mode.GoldenNearest or Vp6Mode.GoldenNear)
        {
            _ = FindNearby(probe, position, Vp6Reference.Golden);
        }

        return mode switch
        {
            Vp6Mode.InterNearest or Vp6Mode.GoldenNearest => new(0, probe.Candidates[0], probe.Candidates[1]),
            Vp6Mode.InterNear or Vp6Mode.GoldenNear => new(0, probe.Candidates[Vp6Geometry.VectorParts], probe.Candidates[Vp6Geometry.VectorParts + 1]),
            Vp6Mode.InterDelta or Vp6Mode.GoldenDelta => WriteDelta(stream, probe, macroblock.DeltaX, macroblock.DeltaY),
            _ => default,
        };
    }

    /// <summary>Writes the four block modes and vectors.</summary>
    /// <param name="stream">The mode stream.</param>
    /// <param name="probe">The decoder state.</param>
    /// <param name="macroblock">The macroblock.</param>
    /// <returns>The last block's vector, which the macroblock keeps.</returns>
    private static Vp6TestBlockVector WriteFourVectors(Vp6TestBoolStream stream, Vp6Stream probe, Vp6TestMacroblock macroblock)
    {
        foreach (var block in macroblock.BlockVectors)
        {
            stream.Literal(block.CodedMode, BlockModeBits);
        }

        Vp6TestBlockVector last = default;
        foreach (var block in macroblock.BlockVectors)
        {
            last = block.CodedMode switch
            {
                DeltaBlock => WriteDelta(stream, probe, block.DeltaX, block.DeltaY),
                NearestBlock => new(0, probe.Candidates[0], probe.Candidates[1]),
                NearBlock => new(0, probe.Candidates[Vp6Geometry.VectorParts], probe.Candidates[Vp6Geometry.VectorParts + 1]),
                _ => default,
            };
        }

        return last;
    }

    /// <summary>Writes a vector delta and gives the vector it makes.</summary>
    /// <param name="stream">The mode stream.</param>
    /// <param name="probe">The decoder state.</param>
    /// <param name="deltaX">The horizontal delta.</param>
    /// <param name="deltaY">The vertical delta.</param>
    /// <returns>The resulting vector.</returns>
    private static Vp6TestBlockVector WriteDelta(Vp6TestBoolStream stream, Vp6Stream probe, int deltaX, int deltaY)
    {
        var useBase = probe.CandidatePosition < DeltaBaseLimit;
        WriteComponent(stream, probe.Model, 0, deltaX);
        WriteComponent(stream, probe.Model, 1, deltaY);
        return new(0, (short)((useBase ? probe.Candidates[0] : 0) + deltaX), (short)((useBase ? probe.Candidates[1] : 0) + deltaY));
    }

    /// <summary>Writes one delta component.</summary>
    /// <param name="stream">The mode stream.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="component">0 for x, 1 for y.</param>
    /// <param name="delta">The delta.</param>
    private static void WriteComponent(Vp6TestBoolStream stream, Vp6Model model, int component, int delta)
    {
        var magnitude = Math.Abs(delta);
        var isLong = magnitude >= LongMagnitude;
        stream.Bool(isLong, model.ShortVector[component]);
        if (isLong)
        {
            var probabilities = model.LongVectorBits.AsSpan(component * Vp6Tables.LongVectorBitCount, Vp6Tables.LongVectorBitCount);
            foreach (var bit in Vp6Tables.LongVectorBitOrder)
            {
                stream.Bool(((magnitude >> bit) & 1) != 0, probabilities[bit]);
            }

            if ((magnitude & HighBits) != 0)
            {
                stream.Bool(((magnitude >> LastBit) & 1) != 0, probabilities[LastBit]);
            }
        }
        else
        {
            stream.Tree(Vp6Tables.ShortVectorTree, model.ShortVectorTree.AsSpan(component * Vp6Tables.ShortVectorNodeCount, Vp6Tables.ShortVectorNodeCount), magnitude);
        }

        if (magnitude != 0)
        {
            stream.Bool(delta < 0, model.VectorSign[component]);
        }
    }

    /// <summary>Mirrors the decoder's nearby vector search.</summary>
    /// <param name="probe">The decoder state.</param>
    /// <param name="position">The macroblock row and column.</param>
    /// <param name="reference">The reference picture.</param>
    /// <returns>The mode context.</returns>
    private static int FindNearby(Vp6Stream probe, Vp6TestPosition position, Vp6Reference reference)
    {
        var candidates = probe.Candidates;
        candidates.AsSpan().Clear();
        var found = 0;
        for (var search = 0; search < SearchPositions; search++)
        {
            var index = Nearby(probe, position, search, reference);
            if (index < 0)
            {
                continue;
            }

            var vectorX = probe.Vectors[index * Vp6Geometry.VectorParts];
            var vectorY = probe.Vectors[(index * Vp6Geometry.VectorParts) + 1];
            if ((vectorX == candidates[0] && vectorY == candidates[1]) || (vectorX == 0 && vectorY == 0))
            {
                continue;
            }

            candidates[found * Vp6Geometry.VectorParts] = vectorX;
            candidates[(found * Vp6Geometry.VectorParts) + 1] = vectorY;
            if (found == 1)
            {
                return 0;
            }

            found = 1;
            probe.CandidatePosition = search;
        }

        return found + 1;
    }

    /// <summary>Finds a searched macroblock inside the picture that predicts from a reference.</summary>
    /// <param name="probe">The decoder state.</param>
    /// <param name="position">The macroblock row and column.</param>
    /// <param name="search">The search position.</param>
    /// <param name="reference">The reference picture.</param>
    /// <returns>The macroblock index, or -1.</returns>
    private static int Nearby(Vp6Stream probe, Vp6TestPosition position, int search, Vp6Reference reference)
    {
        var x = position.Column + Vp6Tables.NearbyMacroblockOffsets[search * Vp6Geometry.VectorParts];
        var y = position.Row + Vp6Tables.NearbyMacroblockOffsets[(search * Vp6Geometry.VectorParts) + 1];
        if (x < 0 || x >= probe.Columns || y < 0 || y >= probe.Rows)
        {
            return -1;
        }

        var index = (y * probe.Columns) + x;
        return Vp6Tables.ModeReference[probe.Modes[index]] == (byte)reference ? index : -1;
    }
}
