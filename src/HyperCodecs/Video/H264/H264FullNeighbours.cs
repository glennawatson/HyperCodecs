// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Finds the macroblocks around a macroblock and where their samples are, as clauses 6.4.8 to 6.4.12 of ITU-T H.264 describe.</summary>
internal static class H264FullNeighbours
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>Starts a macroblock: gives it its place in the picture and finds the macroblocks that surround it.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the macroblock.</param>
    internal static void Start(H264FullSlice slice, int address)
    {
        var macroblock = slice.Macroblock;
        var width = slice.WidthMacroblocks;
        macroblock.Address = address;
        if (slice.MacroblockAdaptiveFrameField)
        {
            var pair = address >> 1;
            var pairRow = pair / width;
            macroblock.Column = pair % width;
            macroblock.Row = (pairRow << 1) + (address & 1);
            macroblock.IsBottom = (address & 1) != 0;
            FindSurrounding(slice, pair, macroblock.Column, pairRow, Twice);
            return;
        }

        macroblock.Column = address % width;
        macroblock.Row = address / width;
        macroblock.IsBottom = false;
        FindSurrounding(slice, address, macroblock.Column, macroblock.Row, 1);
    }

    /// <summary>Checks whether a macroblock is available to the slice being decoded: decoded, and in the same slice.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <returns>The address when the macroblock is available, otherwise -1.</returns>
    internal static int Available(H264FullSlice slice, int address) => slice.Picture.SliceNumber[address] == slice.Number ? address : -1;

    /// <summary>Checks whether a location lies below the current macroblock, or to the right of it on rows that are not above it, where nothing has been decoded yet.</summary>
    /// <param name="x">The column relative to the current macroblock's upper-left sample.</param>
    /// <param name="y">The row relative to the current macroblock's upper-left sample.</param>
    /// <param name="maximumWidth">The width of the macroblock in the plane the location is in.</param>
    /// <param name="maximumHeight">The height of the macroblock in the plane the location is in.</param>
    /// <returns><see langword="true"/> when the location has not been decoded.</returns>
    internal static bool IsNotYetDecoded(int x, int y, int maximumWidth, int maximumHeight) => y >= maximumHeight || (x >= maximumWidth && y >= 0);

    /// <summary>Finds the macroblock that holds a location near the current macroblock and the location within it.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="x">The column relative to the current macroblock's upper-left sample.</param>
    /// <param name="y">The row relative to the current macroblock's upper-left sample.</param>
    /// <param name="maximumWidth">The width of the macroblock in the plane the location is in.</param>
    /// <param name="maximumHeight">The height of the macroblock in the plane the location is in.</param>
    /// <returns>The location, with address -1 when it is not available.</returns>
    internal static H264FullLocation Locate(H264FullSlice slice, int x, int y, int maximumWidth, int maximumHeight)
    {
        var macroblock = slice.Macroblock;
        if (IsNotYetDecoded(x, y, maximumWidth, maximumHeight))
        {
            return H264FullLocation.Unavailable;
        }

        if (y >= 0 && IsInside(x, maximumWidth))
        {
            return new(macroblock.Address, x, y);
        }

        if (slice.MacroblockAdaptiveFrameField)
        {
            return LocateInPair(slice, x, y, maximumWidth, maximumHeight);
        }

        var address = x < 0 && y >= 0 ? macroblock.AddressA : SurroundingAddress(macroblock, x, maximumWidth);
        return address < 0 ? H264FullLocation.Unavailable : Wrap(address, x, y, maximumWidth, maximumHeight);
    }

    /// <summary>Gets where the samples of a macroblock lie in a plane of the frame being decoded.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane, 0 for luma.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <returns>The geometry.</returns>
    internal static H264FullGeometry GeometryOf(H264FullSlice slice, int plane, int address)
    {
        var stride = slice.Frame.PlaneWidth(FramePlane(slice, plane));
        var planeWidth = PlaneMacroblockWidth(slice, plane);
        var planeHeight = PlaneMacroblockHeight(slice, plane);
        var width = slice.WidthMacroblocks;
        if (slice.MacroblockAdaptiveFrameField)
        {
            return GeometryInPair(slice, address, stride, planeWidth, planeHeight);
        }

        var column = address % width;
        var row = address / width;
        if (!slice.FieldPicture)
        {
            return new((row * planeHeight * stride) + (column * planeWidth), stride);
        }

        var parity = slice.Structure == H264FullStructure.Bottom ? stride : 0;
        return new(parity + (row * planeHeight * stride * Twice) + (column * planeWidth), stride * Twice);
    }

    /// <summary>Gets the plane of the frame that a colour plane of the macroblock is stored in: a slice of separately coded planes decodes into the plane it names.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane the macroblock decoding works on, 0 for luma.</param>
    /// <returns>The index of the plane in the frame.</returns>
    internal static int FramePlane(H264FullSlice slice, int plane) => slice.SequenceParameterSet.SeparateColourPlanes ? slice.ColourPlane : plane;

    /// <summary>Gets the width of a macroblock in a colour plane.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <returns>The samples.</returns>
    internal static int PlaneMacroblockWidth(H264FullSlice slice, int plane) => plane == 0 || !IsSubsampled(slice) ? H264Picture.LumaSize : slice.ChromaMacroblockWidth;

    /// <summary>Gets the height of a macroblock in a colour plane.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="plane">The colour plane.</param>
    /// <returns>The lines.</returns>
    internal static int PlaneMacroblockHeight(H264FullSlice slice, int plane) => plane == 0 || !IsSubsampled(slice) ? H264Picture.LumaSize : slice.ChromaMacroblockHeight;

    /// <summary>Checks whether a column lies inside the width of a macroblock.</summary>
    /// <param name="x">The column.</param>
    /// <param name="maximumWidth">The width of the macroblock.</param>
    /// <returns>Whether the column is inside.</returns>
    private static bool IsInside(int x, int maximumWidth) => x >= 0 && x < maximumWidth;

    /// <summary>Checks whether the chroma of the slice has fewer samples than its luma.</summary>
    /// <param name="slice">The slice.</param>
    /// <returns>Whether the chroma is subsampled.</returns>
    private static bool IsSubsampled(H264FullSlice slice) => slice.ChromaArrayType is 1 or Twice;

    /// <summary>Finds the macroblocks to the left, above, above and to the right, and above and to the left of the current macroblock or pair.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="unit">The number of the macroblock, or of the pair.</param>
    /// <param name="column">The column of the macroblock or pair.</param>
    /// <param name="row">The row of the macroblock or pair.</param>
    /// <param name="scale">How many macroblock addresses each unit covers.</param>
    private static void FindSurrounding(H264FullSlice slice, int unit, int column, int row, int scale)
    {
        var macroblock = slice.Macroblock;
        var width = slice.WidthMacroblocks;
        macroblock.AddressA = column > 0 ? Available(slice, (unit - 1) * scale) : -1;
        macroblock.AddressB = row > 0 ? Available(slice, (unit - width) * scale) : -1;
        macroblock.AddressC = row > 0 && column < width - 1 ? Available(slice, (unit - width + 1) * scale) : -1;
        macroblock.AddressD = row > 0 && column > 0 ? Available(slice, (unit - width - 1) * scale) : -1;
    }

    /// <summary>Picks the address of the macroblock a location lies in, for a location above the macroblock or to its left.</summary>
    /// <param name="macroblock">The current macroblock.</param>
    /// <param name="x">The column relative to the macroblock.</param>
    /// <param name="maximumWidth">The width of the macroblock in the plane.</param>
    /// <returns>The address of the macroblock above and to the left, above, or above and to the right, or the address to the left when the column is negative and the row is not.</returns>
    private static int SurroundingAddress(H264FullMacroblock macroblock, int x, int maximumWidth)
    {
        if (x < 0)
        {
            return macroblock.AddressD;
        }

        return x < maximumWidth ? macroblock.AddressB : macroblock.AddressC;
    }

    /// <summary>Gets where the samples of a macroblock of a frame of macroblock pairs lie.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="stride">The distance between lines of the plane.</param>
    /// <param name="planeWidth">The width of a macroblock in the plane.</param>
    /// <param name="planeHeight">The height of a macroblock in the plane.</param>
    /// <returns>The geometry.</returns>
    private static H264FullGeometry GeometryInPair(H264FullSlice slice, int address, int stride, int planeWidth, int planeHeight)
    {
        var pair = address >> 1;
        var pairColumn = pair % slice.WidthMacroblocks;
        var origin = pair / slice.WidthMacroblocks * Twice * planeHeight;
        var bottom = address & 1;
        var isField = slice.Picture.FieldMacroblock[address];
        var line = isField ? origin + bottom : origin + (bottom * planeHeight);
        return new((line * stride) + (pairColumn * planeWidth), isField ? stride * Twice : stride);
    }

    /// <summary>Finds the location in a frame of a macroblock pair, as Table 6-4 does.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="x">The column relative to the current macroblock.</param>
    /// <param name="y">The row relative to the current macroblock.</param>
    /// <param name="maximumWidth">The width of the macroblock in the plane.</param>
    /// <param name="maximumHeight">The height of the macroblock in the plane.</param>
    /// <returns>The location.</returns>
    private static H264FullLocation LocateInPair(H264FullSlice slice, int x, int y, int maximumWidth, int maximumHeight)
    {
        var macroblock = slice.Macroblock;
        var currentIsFrame = !macroblock.Field;
        var isTop = !macroblock.IsBottom;
        if (y >= 0)
        {
            return macroblock.AddressA < 0 ? H264FullLocation.Unavailable : LocateLeft(slice, y, maximumWidth, maximumHeight, currentIsFrame, isTop);
        }

        if (!isTop && currentIsFrame)
        {
            return LocateAboveBottomFrame(slice, x, y, maximumWidth, maximumHeight);
        }

        var pair = SurroundingAddress(macroblock, x, maximumWidth);
        if (pair < 0)
        {
            return H264FullLocation.Unavailable;
        }

        // Above the macroblock: a frame macroblock in the top of a pair, or any field macroblock, looks into the macroblock pair above.
        if (currentIsFrame || !isTop)
        {
            return Wrap(pair + 1, x, y, maximumWidth, maximumHeight);
        }

        return slice.Picture.FieldMacroblock[pair] ? Wrap(pair, x, y, maximumWidth, maximumHeight) : Wrap(pair + 1, x, y * Twice, maximumWidth, maximumHeight);
    }

    /// <summary>Finds a location above a frame macroblock that is the bottom one of its pair.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="x">The column relative to the current macroblock.</param>
    /// <param name="y">The row relative to the current macroblock, below 0.</param>
    /// <param name="maximumWidth">The width of the macroblock in the plane.</param>
    /// <param name="maximumHeight">The height of the macroblock in the plane.</param>
    /// <returns>The location.</returns>
    private static H264FullLocation LocateAboveBottomFrame(H264FullSlice slice, int x, int y, int maximumWidth, int maximumHeight)
    {
        if (x < 0)
        {
            return LocateCornerOfBottomFrame(slice, maximumWidth, maximumHeight);
        }

        return x < maximumWidth ? Wrap(slice.Macroblock.Address - 1, x, y, maximumWidth, maximumHeight) : H264FullLocation.Unavailable;
    }

    /// <summary>Finds the location above and to the left of a frame macroblock that is the bottom one of its pair: it lies in the pair to the left.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="maximumWidth">The width of the macroblock in the plane.</param>
    /// <param name="maximumHeight">The height of the macroblock in the plane.</param>
    /// <returns>The location.</returns>
    private static H264FullLocation LocateCornerOfBottomFrame(H264FullSlice slice, int maximumWidth, int maximumHeight)
    {
        var left = slice.Macroblock.AddressA;
        if (left < 0)
        {
            return H264FullLocation.Unavailable;
        }

        return slice.Picture.FieldMacroblock[left] ? Wrap(left + 1, -1, (-1 + maximumHeight) >> 1, maximumWidth, maximumHeight) : Wrap(left, -1, -1, maximumWidth, maximumHeight);
    }

    /// <summary>Finds a location in the macroblock pair to the left.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="y">The row relative to the current macroblock.</param>
    /// <param name="maximumWidth">The width of the macroblock in the plane.</param>
    /// <param name="maximumHeight">The height of the macroblock in the plane.</param>
    /// <param name="currentIsFrame">Whether the current macroblock is a frame macroblock.</param>
    /// <param name="isTop">Whether the current macroblock is the top one of its pair.</param>
    /// <returns>The location.</returns>
    private static H264FullLocation LocateLeft(H264FullSlice slice, int y, int maximumWidth, int maximumHeight, bool currentIsFrame, bool isTop)
    {
        var left = slice.Macroblock.AddressA;
        var leftIsFrame = !slice.Picture.FieldMacroblock[left];
        if (currentIsFrame)
        {
            if (leftIsFrame)
            {
                return Wrap(isTop ? left : left + 1, -1, y, maximumWidth, maximumHeight);
            }

            return Wrap((y & 1) == 0 ? left : left + 1, -1, isTop ? y >> 1 : (y + maximumHeight) >> 1, maximumWidth, maximumHeight);
        }

        if (!leftIsFrame)
        {
            return Wrap(isTop ? left : left + 1, -1, y, maximumWidth, maximumHeight);
        }

        var doubled = (y << 1) + (isTop ? 0 : 1);
        return y < maximumHeight / Twice ? Wrap(left, -1, doubled, maximumWidth, maximumHeight) : Wrap(left + 1, -1, doubled - maximumHeight, maximumWidth, maximumHeight);
    }

    /// <summary>Wraps a location into the macroblock that holds it.</summary>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="x">The column, which may be below 0 or beyond the width.</param>
    /// <param name="y">The row, which may be below 0.</param>
    /// <param name="maximumWidth">The width of the macroblock in the plane.</param>
    /// <param name="maximumHeight">The height of the macroblock in the plane.</param>
    /// <returns>The location.</returns>
    private static H264FullLocation Wrap(int address, int x, int y, int maximumWidth, int maximumHeight) =>
        new(address, (x + maximumWidth) % maximumWidth, (y + maximumHeight) % maximumHeight);
}
