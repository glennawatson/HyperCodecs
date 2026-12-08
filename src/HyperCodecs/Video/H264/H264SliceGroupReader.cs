// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>Reads the slice group part of a picture parameter set.</summary>
internal static class H264SliceGroupReader
{
    /// <summary>The message of an exception for slice groups that are damaged.</summary>
    private const string Damaged = "An H.264 picture parameter set is damaged.";

    /// <summary>The most slice groups a picture may have.</summary>
    private const int MaxGroups = 8;

    /// <summary>The slice group map type that gives each slice group a run of map units in turn.</summary>
    private const int InterleavedType = 0;

    /// <summary>The slice group map type that gives slice groups rectangles.</summary>
    private const int RectangleType = 2;

    /// <summary>The first slice group map type whose slice group grows and shrinks with the slice group change cycle.</summary>
    private const int FirstEvolvingType = 3;

    /// <summary>The last slice group map type whose slice group grows and shrinks with the slice group change cycle.</summary>
    private const int LastEvolvingType = 5;

    /// <summary>The slice group map type that names the slice group of every map unit.</summary>
    private const int ExplicitType = 6;

    /// <summary>The most map units a picture may have, which bounds the size of an explicit map.</summary>
    private const int MaxMapUnits = 1_024 * 1_024;

    /// <summary>Reads the slice groups of a picture parameter set.</summary>
    /// <param name="reader">The bits, positioned after the number of slice groups minus 1.</param>
    /// <param name="countMinusOne">The number of slice groups minus 1, which is more than 0.</param>
    /// <returns>The slice groups.</returns>
    /// <exception cref="InvalidDataException">The slice groups are damaged.</exception>
    internal static H264SliceGroups Read(ref MostSignificantBitReader reader, int countMinusOne)
    {
        var count = countMinusOne + 1;
        if (count > MaxGroups)
        {
            throw new InvalidDataException(Damaged);
        }

        var mapType = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        int[] runLengths = [];
        int[] topLeft = [];
        int[] bottomRight = [];
        int[] identifiers = [];
        var changeDirection = false;
        var changeRate = 0;
        if (mapType == InterleavedType)
        {
            runLengths = ReadNumbers(ref reader, count, 1);
        }
        else if (mapType == RectangleType)
        {
            ReadRectangles(ref reader, count - 1, out topLeft, out bottomRight);
        }
        else if (mapType is >= FirstEvolvingType and <= LastEvolvingType)
        {
            changeDirection = reader.ReadBit();
            changeRate = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        }
        else if (mapType == ExplicitType)
        {
            identifiers = ReadIdentifiers(ref reader, count);
        }
        else
        {
            // Types 1 (dispersed) has no more syntax; anything above 6 is not allowed.
            ThrowIfBeyondTypes(mapType);
        }

        return new(count, mapType, runLengths, topLeft, bottomRight, changeDirection, changeRate, identifiers);
    }

    /// <summary>Rejects a slice group map type that does not exist.</summary>
    /// <param name="mapType">The map type.</param>
    /// <exception cref="InvalidDataException">The map type is above 6.</exception>
    private static void ThrowIfBeyondTypes(int mapType)
    {
        if (mapType > ExplicitType)
        {
            throw new InvalidDataException(Damaged);
        }
    }

    /// <summary>Reads a list of numbers coded as ue(v), each with an offset added.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="count">How many numbers.</param>
    /// <param name="offset">What to add to each.</param>
    /// <returns>The numbers.</returns>
    private static int[] ReadNumbers(ref MostSignificantBitReader reader, int count, int offset)
    {
        var numbers = new int[count];
        for (var index = 0; index < count; index++)
        {
            numbers[index] = offset + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        }

        return numbers;
    }

    /// <summary>Reads the rectangles of the slice groups of map type 2.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="count">The number of rectangles.</param>
    /// <param name="topLeft">Receives the first map unit of each rectangle.</param>
    /// <param name="bottomRight">Receives the last map unit of each rectangle.</param>
    private static void ReadRectangles(ref MostSignificantBitReader reader, int count, out int[] topLeft, out int[] bottomRight)
    {
        topLeft = new int[count];
        bottomRight = new int[count];
        for (var index = 0; index < count; index++)
        {
            topLeft[index] = (int)ExponentialGolomb.ReadUnsigned(ref reader);
            bottomRight[index] = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        }
    }

    /// <summary>Reads the explicit slice group of every map unit of map type 6.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="count">The number of slice groups.</param>
    /// <returns>The slice group of each map unit.</returns>
    /// <exception cref="InvalidDataException">The map has too many map units or names a slice group that does not exist.</exception>
    private static int[] ReadIdentifiers(ref MostSignificantBitReader reader, int count)
    {
        var unitsMinusOne = ExponentialGolomb.ReadUnsigned(ref reader);
        if (unitsMinusOne >= MaxMapUnits)
        {
            throw new InvalidDataException(Damaged);
        }

        var units = (int)unitsMinusOne + 1;
        var bits = BitOperations.Log2((uint)(count - 1)) + 1;
        var identifiers = new int[units];
        for (var index = 0; index < units; index++)
        {
            identifiers[index] = (int)reader.Read(bits);
            if (identifiers[index] >= count || reader.IsOverrun)
            {
                throw new InvalidDataException(Damaged);
            }
        }

        return identifiers;
    }
}
