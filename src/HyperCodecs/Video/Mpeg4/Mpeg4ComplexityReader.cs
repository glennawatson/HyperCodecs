// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Reads the complexity estimation header of a video object layer and totals the bits it adds to each picture header.</summary>
internal static class Mpeg4ComplexityReader
{
    /// <summary>The bits of the estimation method.</summary>
    private const int MethodBits = 2;

    /// <summary>The estimation method that adds the second version flags.</summary>
    private const int VersionTwoMethod = 1;

    /// <summary>The bits an estimate adds to a picture header.</summary>
    private const int FieldBits = 8;

    /// <summary>The bits the variable-length code size estimate adds to a picture header.</summary>
    private const int SmallFieldBits = 4;

    /// <summary>The number of shape estimate flags.</summary>
    private const int ShapeFlags = 6;

    /// <summary>The number of intra and inter texture estimate flags of the first set that apply to predicted pictures.</summary>
    private const int PredictedBlockFlags = 2;

    /// <summary>The number of coefficient estimate flags of the second texture set that use eight bits.</summary>
    private const int CoefficientFlags = 3;

    /// <summary>The number of motion compensation flags that apply to predicted pictures in the first part of the group.</summary>
    private const int MotionFlags = 2;

    /// <summary>The number of motion compensation flags that apply to predicted pictures in the second part of the group.</summary>
    private const int HalfPixelFlags = 3;

    /// <summary>Reads the header, starting at the complexity estimation disable flag.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The number of bits to skip in each kind of picture header.</returns>
    /// <exception cref="InvalidDataException">The estimation method is not defined.</exception>
    internal static Mpeg4ComplexityBits Read(scoped ref MostSignificantBitReader bits)
    {
        if (bits.ReadBit())
        {
            return default;
        }

        var method = (int)bits.Read(MethodBits);
        if (method > VersionTwoMethod)
        {
            throw new InvalidDataException("An MPEG-4 layer has an invalid complexity estimation method.");
        }

        var total = ReadShape(ref bits) + ReadTextureBlocks(ref bits);
        bits.Skip(1);
        total += ReadTextureCoefficients(ref bits) + ReadMotion(ref bits);
        bits.Skip(1);
        return method == VersionTwoMethod ? total + ReadVersionTwo(ref bits) : total;
    }

    /// <summary>Reads one group of estimate flags and totals the bits their pictures add.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="flags">The number of flags.</param>
    /// <param name="bitsPerFlag">The bits each set flag adds to a picture header.</param>
    /// <returns>The total.</returns>
    private static int CountFlags(scoped ref MostSignificantBitReader bits, int flags, int bitsPerFlag)
    {
        var total = 0;
        for (var index = 0; index < flags; index++)
        {
            total += bits.ReadBit() ? bitsPerFlag : 0;
        }

        return total;
    }

    /// <summary>Reads the shape estimate flags.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The bits they add.</returns>
    private static Mpeg4ComplexityBits ReadShape(scoped ref MostSignificantBitReader bits) =>
        bits.ReadBit() ? default : new(CountFlags(ref bits, ShapeFlags, FieldBits), 0, 0);

    /// <summary>Reads the first set of texture estimate flags.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The bits they add.</returns>
    private static Mpeg4ComplexityBits ReadTextureBlocks(scoped ref MostSignificantBitReader bits)
    {
        if (bits.ReadBit())
        {
            return default;
        }

        var intraBlocks = CountFlags(ref bits, 1, FieldBits);
        var predictedBlocks = CountFlags(ref bits, PredictedBlockFlags, FieldBits);
        return new(intraBlocks + CountFlags(ref bits, 1, FieldBits), predictedBlocks, 0);
    }

    /// <summary>Reads the second set of texture estimate flags.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The bits they add.</returns>
    private static Mpeg4ComplexityBits ReadTextureCoefficients(scoped ref MostSignificantBitReader bits)
    {
        if (bits.ReadBit())
        {
            return default;
        }

        var coefficients = CountFlags(ref bits, CoefficientFlags, FieldBits);
        return new(coefficients + CountFlags(ref bits, 1, SmallFieldBits), 0, 0);
    }

    /// <summary>Reads the motion compensation estimate flags.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The bits they add.</returns>
    private static Mpeg4ComplexityBits ReadMotion(scoped ref MostSignificantBitReader bits)
    {
        if (bits.ReadBit())
        {
            return default;
        }

        var predicted = CountFlags(ref bits, MotionFlags, FieldBits);
        var bidirectional = CountFlags(ref bits, 1, FieldBits);
        return new(0, predicted + CountFlags(ref bits, HalfPixelFlags, FieldBits), bidirectional);
    }

    /// <summary>Reads the estimate flags of the second version.</summary>
    /// <param name="bits">The reader.</param>
    /// <returns>The bits they add.</returns>
    private static Mpeg4ComplexityBits ReadVersionTwo(scoped ref MostSignificantBitReader bits)
    {
        if (bits.ReadBit())
        {
            return default;
        }

        var intra = CountFlags(ref bits, 1, FieldBits);
        return new(intra, CountFlags(ref bits, 1, FieldBits), 0);
    }
}
