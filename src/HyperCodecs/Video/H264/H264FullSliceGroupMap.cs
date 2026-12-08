// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Works out which slice group each macroblock belongs to (clause 8.2.2 of ITU-T H.264).</summary>
internal static class H264FullSliceGroupMap
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The map type that gives each slice group a run of map units in turn.</summary>
    private const int Interleaved = 0;

    /// <summary>The map type that spreads the slice groups over the picture.</summary>
    private const int Dispersed = 1;

    /// <summary>The map type that gives slice groups rectangles.</summary>
    private const int Foreground = 2;

    /// <summary>The map type that grows a box out of the middle of the picture.</summary>
    private const int BoxOut = 3;

    /// <summary>The map type that fills the picture in raster order.</summary>
    private const int RasterScan = 4;

    /// <summary>The map type that wipes across the picture.</summary>
    private const int Wipe = 5;

    /// <summary>Builds the map from macroblock addresses to slice groups.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="groups">The slice groups of the picture parameter set.</param>
    /// <param name="changeCycle">The slice group change cycle of the slice header.</param>
    /// <param name="structureIsField">Whether the picture is a field.</param>
    /// <param name="macroblockAdaptiveFrameField">Whether the picture is a frame of macroblock pairs.</param>
    /// <param name="mapUnits">Scratch memory for the map of map units, which the call may replace with a larger array.</param>
    /// <param name="map">Receives the map, which the call may replace with a larger array.</param>
    /// <returns>The number of macroblocks the map holds.</returns>
    internal static int Build(
        H264SequenceParameterSet sequenceParameterSet,
        H264SliceGroups groups,
        int changeCycle,
        bool structureIsField,
        bool macroblockAdaptiveFrameField,
        ref int[] mapUnits,
        ref int[] map)
    {
        var width = sequenceParameterSet.WidthInMacroblocks;
        var heightInUnits = sequenceParameterSet.HeightInMapUnits;
        var unitCount = width * heightInUnits;
        var macroblockCount = structureIsField ? width * (sequenceParameterSet.HeightInMacroblocks >> 1) : width * sequenceParameterSet.HeightInMacroblocks;
        if (mapUnits.Length < unitCount)
        {
            mapUnits = new int[unitCount];
        }

        if (map.Length < macroblockCount)
        {
            map = new int[macroblockCount];
        }

        BuildUnits(groups, changeCycle, width, heightInUnits, mapUnits);
        for (var index = 0; index < macroblockCount; index++)
        {
            var unit = UnitOf(index, width, sequenceParameterSet.FrameMacroblocksOnly || structureIsField, macroblockAdaptiveFrameField);
            map[index] = mapUnits[Math.Min(unit, unitCount - 1)];
        }

        return macroblockCount;
    }

    /// <summary>Finds the map unit a macroblock belongs to (clause 8.2.2.8).</summary>
    /// <param name="index">The address of the macroblock.</param>
    /// <param name="width">The width of the picture in macroblocks.</param>
    /// <param name="oneToOne">Whether every macroblock is its own map unit.</param>
    /// <param name="macroblockAdaptiveFrameField">Whether the macroblocks are in pairs.</param>
    /// <returns>The map unit.</returns>
    private static int UnitOf(int index, int width, bool oneToOne, bool macroblockAdaptiveFrameField)
    {
        if (oneToOne)
        {
            return index;
        }

        return macroblockAdaptiveFrameField ? index >> 1 : (index / (Twice * width) * width) + (index % width);
    }

    /// <summary>Builds the map of map units.</summary>
    /// <param name="groups">The slice groups.</param>
    /// <param name="changeCycle">The slice group change cycle.</param>
    /// <param name="width">The width of the picture in macroblocks.</param>
    /// <param name="height">The height of the picture in map units.</param>
    /// <param name="units">Receives the slice group of each map unit.</param>
    private static void BuildUnits(H264SliceGroups groups, int changeCycle, int width, int height, int[] units)
    {
        var count = width * height;
        var inGroupZero = Math.Min((long)changeCycle * groups.ChangeRate, count);
        var upperLeft = (int)(groups.ChangeDirection ? count - inGroupZero : inGroupZero);
        var flag = groups.ChangeDirection ? 1 : 0;
        switch (groups.MapType)
        {
            case Interleaved:
                {
                    BuildInterleaved(groups, count, units);
                    break;
                }

            case Dispersed:
                {
                    for (var index = 0; index < count; index++)
                    {
                        units[index] = ((index % width) + ((index / width * groups.Count) / Twice)) % groups.Count;
                    }

                    break;
                }

            case Foreground:
                {
                    BuildForeground(groups, width, count, units);
                    break;
                }

            case BoxOut:
                {
                    BuildBoxOut(width, height, (int)inGroupZero, flag, units);
                    break;
                }

            case RasterScan:
                {
                    for (var index = 0; index < count; index++)
                    {
                        units[index] = index < upperLeft ? flag : 1 - flag;
                    }

                    break;
                }

            case Wipe:
                {
                    BuildWipe(width, height, upperLeft, flag, units);
                    break;
                }

            default:
                {
                    for (var index = 0; index < count; index++)
                    {
                        units[index] = index < groups.Identifiers.Length ? groups.Identifiers[index] : 0;
                    }

                    break;
                }
        }
    }

    /// <summary>Builds the map of interleaved slice groups.</summary>
    /// <param name="groups">The slice groups.</param>
    /// <param name="count">The number of map units.</param>
    /// <param name="units">Receives the map.</param>
    private static void BuildInterleaved(H264SliceGroups groups, int count, int[] units)
    {
        var index = 0;
        do
        {
            for (var group = 0; group < groups.Count && index < count; group++)
            {
                for (var offset = 0; offset < groups.RunLengths[group] && index + offset < count; offset++)
                {
                    units[index + offset] = group;
                }

                index += groups.RunLengths[group];
            }
        }
        while (index < count);
    }

    /// <summary>Builds the map of slice groups that are rectangles.</summary>
    /// <param name="groups">The slice groups.</param>
    /// <param name="width">The width of the picture in macroblocks.</param>
    /// <param name="count">The number of map units.</param>
    /// <param name="units">Receives the map.</param>
    private static void BuildForeground(H264SliceGroups groups, int width, int count, int[] units)
    {
        Array.Fill(units, groups.Count - 1, 0, count);
        for (var group = groups.Count - Twice; group >= 0; group--)
        {
            var top = groups.TopLeft[group] / width;
            var left = groups.TopLeft[group] % width;
            var bottom = groups.BottomRight[group] / width;
            var right = groups.BottomRight[group] % width;
            for (var y = top; y <= bottom; y++)
            {
                for (var x = left; x <= right; x++)
                {
                    if (((y * width) + x) < count)
                    {
                        units[(y * width) + x] = group;
                    }
                }
            }
        }
    }

    /// <summary>Builds the map of a box that grows out of the middle of the picture.</summary>
    /// <param name="width">The width of the picture in macroblocks.</param>
    /// <param name="height">The height of the picture in map units.</param>
    /// <param name="inGroupZero">The number of map units in slice group 0.</param>
    /// <param name="flag">The slice group change direction flag, 0 or 1.</param>
    /// <param name="units">Receives the map.</param>
    private static void BuildBoxOut(int width, int height, int inGroupZero, int flag, int[] units)
    {
        Array.Fill(units, 1, 0, width * height);
        var x = (width - flag) / Twice;
        var y = (height - flag) / Twice;
        var left = x;
        var top = y;
        var right = x;
        var bottom = y;
        var directionX = flag - 1;
        var directionY = flag;
        for (var filled = 0; filled < inGroupZero;)
        {
            filled += Claim(units, (y * width) + x);
            if (directionX == -1 && x == left)
            {
                left = Math.Max(left - 1, 0);
                x = left;
                directionX = 0;
                directionY = (Twice * flag) - 1;
            }
            else if (directionX == 1 && x == right)
            {
                right = Math.Min(right + 1, width - 1);
                x = right;
                directionX = 0;
                directionY = 1 - (Twice * flag);
            }
            else if (directionY == -1 && y == top)
            {
                top = Math.Max(top - 1, 0);
                y = top;
                directionX = 1 - (Twice * flag);
                directionY = 0;
            }
            else if (directionY == 1 && y == bottom)
            {
                bottom = Math.Min(bottom + 1, height - 1);
                y = bottom;
                directionX = (Twice * flag) - 1;
                directionY = 0;
            }
            else
            {
                x += directionX;
                y += directionY;
            }
        }
    }

    /// <summary>Moves a map unit from the second slice group into the first.</summary>
    /// <param name="units">The map.</param>
    /// <param name="index">The map unit.</param>
    /// <returns>1 when the unit was in the second group, otherwise 0.</returns>
    private static int Claim(int[] units, int index)
    {
        if (units[index] != 1)
        {
            return 0;
        }

        units[index] = 0;
        return 1;
    }

    /// <summary>Builds the map of a wipe across the picture.</summary>
    /// <param name="width">The width of the picture in macroblocks.</param>
    /// <param name="height">The height of the picture in map units.</param>
    /// <param name="upperLeft">The number of map units in the first group.</param>
    /// <param name="flag">The slice group change direction flag, 0 or 1.</param>
    /// <param name="units">Receives the map.</param>
    private static void BuildWipe(int width, int height, int upperLeft, int flag, int[] units)
    {
        var counted = 0;
        for (var column = 0; column < width; column++)
        {
            for (var row = 0; row < height; row++)
            {
                units[(row * width) + column] = counted < upperLeft ? flag : 1 - flag;
                counted++;
            }
        }
    }
}
