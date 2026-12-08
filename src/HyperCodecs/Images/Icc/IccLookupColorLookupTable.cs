// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Interpolates ICC lookup entries without expanding the profile table.</summary>
internal static class IccLookupColorLookupTable
{
    /// <summary>The number of lanes used by an ICC.1 connection-space value.</summary>
    internal const int ProfileConnectionSpaceChannels = 3;

    /// <summary>The maximum number of device channels in ICC.1.</summary>
    internal const int MaximumChannels = 15;

    /// <summary>The size of the domain of a packed byte sample.</summary>
    internal const int ByteDomain = byte.MaxValue + 1;

    /// <summary>Limits the prepared byte workspace to grayscale, red-green-blue and cyan-magenta-yellow-black.</summary>
    internal const int MaximumPreparedChannels = 4;

    /// <summary>Leaves short rows on the direct path instead of building a byte table.</summary>
    internal const int MinimumPreparedPixels = ByteDomain + ByteDomain;

    /// <summary>Interpolates the selected cell, with the last three axes treated as a tetrahedron.</summary>
    /// <param name="data">The bounded table in last-axis-fastest order.</param>
    /// <param name="coordinates">The normalized inputs after applying the input curves.</param>
    /// <param name="axes">Scratch storage for the cell coordinates.</param>
    /// <returns>The interpolated three-channel table value.</returns>
    internal static Vector128<float> Sample(scoped IccLookupGrid data, ReadOnlySpan<float> coordinates, Span<IccLookupAxis> axes)
    {
        var node = 0;
        var stride = data.Bytes * ProfileConnectionSpaceChannels;
        for (var index = axes.Length - 1; index >= 0; index--)
        {
            var points = data.Points(index);
            var cell = SelectCell(coordinates[index], points, stride);
            node += cell.Offset;
            axes[index] = cell.Axis;
            stride *= points;
        }

        return Blend(data, axes, node);
    }

    /// <summary>Interpolates a three-axis profile connection space cell in SIMD groups of device channels.</summary>
    /// <param name="grid">The validated three-axis grid in profile connection space order.</param>
    /// <param name="profileConnectionSpace">The three normalized profile connection space coordinates after input stages.</param>
    /// <param name="device">The complete output device channel span.</param>
    internal static void SampleDevice(scoped IccLookupGrid grid, Vector128<float> profileConnectionSpace, Span<float> device)
    {
        const int Last = ProfileConnectionSpaceChannels - 1;
        var stride = grid.Bytes * device.Length;
        var blue = SelectCell(profileConnectionSpace.GetElement(Last), grid.Points(Last), stride);
        stride *= grid.Points(Last);
        var green = SelectCell(profileConnectionSpace.GetElement(1), grid.Points(1), stride);
        stride *= grid.Points(1);
        var red = SelectCell(profileConnectionSpace.GetElement(0), grid.Points(0), stride);
        var node = red.Offset + green.Offset + blue.Offset;
        for (var channel = 0; channel < device.Length; channel += Vector128<float>.Count)
        {
            var destination = device.Slice(channel, Math.Min(Vector128<float>.Count, device.Length - channel));
            var value = ReadDeviceGroup(grid, node + (channel * grid.Bytes), destination.Length, red.Axis, green.Axis, blue.Axis);
            StoreDeviceGroup(value, destination);
        }
    }

    /// <summary>Samples a packed pixel using its precomputed byte cells.</summary>
    /// <param name="grid">The colour lookup grid.</param>
    /// <param name="source">The interleaved device codes beginning with the current pixel.</param>
    /// <param name="table">The byte-domain cells for each device channel in order.</param>
    /// <param name="axes">The scratch for the selected axes.</param>
    /// <returns>The interpolated lookup colour.</returns>
    internal static Vector128<float> SampleBytes(scoped IccLookupGrid grid, ReadOnlySpan<byte> source, ReadOnlySpan<IccLookupByteCell> table, Span<IccLookupAxis> axes)
    {
        var node = 0;
        for (var channel = 0; channel < axes.Length; channel++)
        {
            var cell = table[(channel * ByteDomain) + source[channel]];
            axes[channel] = cell.Axis;
            node += cell.Offset;
        }

        return Blend(grid, axes, node);
    }

    /// <summary>Finds an axis cell and its fractional coordinate from the normalized input.</summary>
    /// <param name="value">The transformed input.</param>
    /// <param name="points">The number of nodes on the axis.</param>
    /// <param name="stride">The byte distance between those nodes.</param>
    /// <returns>The cell address and interpolation coordinate.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IccLookupByteCell SelectCell(float value, int points, int stride)
    {
        var cells = points - 1;
        var position = Unit(value) * cells;
        var lower = Math.Min((int)position, cells - 1);
        return new(lower * stride, new(stride, position - lower));
    }

    /// <summary>Reads one tabulated value, preserving both bytes of a 16-bit entry.</summary>
    /// <param name="values">The table bytes.</param>
    /// <param name="offset">The entry's byte offset.</param>
    /// <param name="bytes">The number of bytes per entry.</param>
    /// <returns>The normalized table value.</returns>
    internal static float ReadUnit(ReadOnlySpan<byte> values, int offset, int bytes) => bytes == 1
        ? values[offset] * (1F / byte.MaxValue)
        : BinaryPrimitives.ReadUInt16BigEndian(values[offset..]) * (1F / ushort.MaxValue);

    /// <summary>Clips a device coordinate to its table domain, treating NaN as zero.</summary>
    /// <param name="value">The input coordinate.</param>
    /// <returns>A finite value between zero and one.</returns>
    internal static float Unit(float value) => value > 0 ? Math.Min(value, 1) : 0;

    /// <summary>Normalizes one packed device pixel to the lookup domain.</summary>
    /// <param name="source">The packed channel bytes.</param>
    /// <param name="destination">The normalized values to fill.</param>
    internal static void LoadBytes(ReadOnlySpan<byte> source, Span<float> destination)
    {
        const float Scale = 1F / byte.MaxValue;
        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = source[index] * Scale;
        }
    }

    /// <summary>Linearly interpolates any outer dimensions around the innermost cell.</summary>
    /// <param name="data">The bounded colour lookup table.</param>
    /// <param name="axes">The active cell coordinates.</param>
    /// <param name="node">The current cell's base byte index.</param>
    /// <returns>The interpolated output triplet.</returns>
    internal static Vector128<float> Blend(scoped IccLookupGrid data, ReadOnlySpan<IccLookupAxis> axes, int node)
    {
        if (axes.IsEmpty)
        {
            return Load(data, node);
        }

        if (axes.Length == ProfileConnectionSpaceChannels)
        {
            return Tetrahedron(data, axes, node);
        }

        if (axes.Length == ProfileConnectionSpaceChannels + 1)
        {
            return BlendFourAxes(data, axes[0], axes[1..], node);
        }

        var axis = axes[0];
        if (axis.Fraction >= 1)
        {
            return Blend(data, axes[1..], node + axis.Stride);
        }

        var low = Blend(data, axes[1..], node);
        return axis.Fraction <= 0 ? low : low + ((Blend(data, axes[1..], node + axis.Stride) - low) * axis.Fraction);
    }

    /// <summary>Interpolates the two cyan-magenta-yellow-black tetrahedra without recursive span processing.</summary>
    /// <param name="data">The bounded colour lookup table.</param>
    /// <param name="outer">The axis choosing between the two tetrahedra.</param>
    /// <param name="inner">The three coordinates within each tetrahedron.</param>
    /// <param name="node">The lower tetrahedron's byte offset.</param>
    /// <returns>The interpolated output triplet.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> BlendFourAxes(scoped IccLookupGrid data, IccLookupAxis outer, ReadOnlySpan<IccLookupAxis> inner, int node)
    {
        if (outer.Fraction >= 1)
        {
            return Tetrahedron(data, inner, node + outer.Stride);
        }

        var low = Tetrahedron(data, inner, node);
        return outer.Fraction <= 0 ? low : low + ((Tetrahedron(data, inner, node + outer.Stride) - low) * outer.Fraction);
    }

    /// <summary>Accumulates the weighted edge differences along the selected simplex.</summary>
    /// <param name="data">The bounded colour lookup table.</param>
    /// <param name="axes">The three inner coordinates.</param>
    /// <param name="node">The first vertex's byte index.</param>
    /// <returns>The interpolated output triplet.</returns>
    private static Vector128<float> Tetrahedron(scoped IccLookupGrid data, ReadOnlySpan<IccLookupAxis> axes, int node)
    {
        const int LastAxis = ProfileConnectionSpaceChannels - 1;
        var first = axes[0];
        var second = axes[1];
        var third = axes[LastAxis];
        second = Order(ref first, second);
        third = Order(ref second, third);
        second = Order(ref first, second);
        var origin = Load(data, node);
        if (first.Fraction <= 0)
        {
            return origin;
        }

        var corner = node + first.Stride;
        var alongFirst = Load(data, corner);
        var alongSecond = Load(data, corner + second.Stride);
        var far = Load(data, corner + second.Stride + third.Stride);
        return origin + ((alongFirst - origin) * first.Fraction) + ((alongSecond - alongFirst) * second.Fraction) + ((far - alongSecond) * third.Fraction);
    }

    /// <summary>Blends one group of device channels linearly on each profile connection space axis.</summary>
    /// <param name="grid">The validated table.</param>
    /// <param name="node">The start of this channel group in the lower vertex.</param>
    /// <param name="count">The meaningful lanes, one through four.</param>
    /// <param name="x">The first profile connection space axis.</param>
    /// <param name="y">The second profile connection space axis.</param>
    /// <param name="z">The final profile connection space axis.</param>
    /// <returns>The interpolated device samples.</returns>
    private static Vector128<float> ReadDeviceGroup(scoped IccLookupGrid grid, int node, int count, IccLookupAxis x, IccLookupAxis y, IccLookupAxis z)
    {
        if (x.Fraction >= 1)
        {
            return ReadDevicePlane(grid, node + x.Stride, count, y, z);
        }

        var low = ReadDevicePlane(grid, node, count, y, z);
        return x.Fraction <= 0 ? low : low + ((ReadDevicePlane(grid, node + x.Stride, count, y, z) - low) * x.Fraction);
    }

    /// <summary>Interpolates the last two axes of a device group without recursion.</summary>
    /// <param name="grid">The validated colour lookup table.</param>
    /// <param name="node">The byte offset within the nearest node.</param>
    /// <param name="count">The number of meaningful device lanes.</param>
    /// <param name="y">The next profile connection space axis.</param>
    /// <param name="z">The final profile connection space axis.</param>
    /// <returns>The interpolated device samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> ReadDevicePlane(scoped IccLookupGrid grid, int node, int count, IccLookupAxis y, IccLookupAxis z)
    {
        if (y.Fraction >= 1)
        {
            return ReadDeviceLine(grid, node + y.Stride, count, z);
        }

        var low = ReadDeviceLine(grid, node, count, z);
        return y.Fraction <= 0 ? low : low + ((ReadDeviceLine(grid, node + y.Stride, count, z) - low) * y.Fraction);
    }

    /// <summary>Interpolates neighbouring device values along the last profile connection space axis.</summary>
    /// <param name="grid">The bounded lookup table.</param>
    /// <param name="node">The byte offset of the lower node.</param>
    /// <param name="count">The number of meaningful device lanes.</param>
    /// <param name="z">The last axis between the nodes.</param>
    /// <returns>The interpolated device group.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> ReadDeviceLine(scoped IccLookupGrid grid, int node, int count, IccLookupAxis z)
    {
        if (z.Fraction >= 1)
        {
            return LoadDevice(grid, node + z.Stride, count);
        }

        var low = LoadDevice(grid, node, count);
        return z.Fraction <= 0 ? low : low + ((LoadDevice(grid, node + z.Stride, count) - low) * z.Fraction);
    }

    /// <summary>Reads only the available channels of a device group within a node.</summary>
    /// <param name="grid">The bounded table.</param>
    /// <param name="node">The first byte in the selected group.</param>
    /// <param name="count">The number of valid channels in this group.</param>
    /// <returns>Up to four normalized device samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> LoadDevice(scoped IccLookupGrid grid, int node, int count)
    {
        const int Third = ProfileConnectionSpaceChannels - 1;
        var values = grid.Values[node..];
        var bytes = grid.Bytes;
        if (count == Vector128<float>.Count)
        {
            return LoadFourDeviceChannels(values, bytes);
        }

        return Vector128.Create(
            ReadUnit(values, 0, bytes),
            count > 1 ? ReadUnit(values, bytes, bytes) : 0,
            count > Third ? ReadUnit(values, bytes + bytes, bytes) : 0,
            0);
    }

    /// <summary>Unpacks a complete four-channel vertex before SIMD normalization.</summary>
    /// <param name="values">At least four complete colour lookup table codes.</param>
    /// <param name="bytes">The bytes per code.</param>
    /// <returns>Four normalized device codes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> LoadFourDeviceChannels(ReadOnlySpan<byte> values, int bytes)
    {
        const int Byte = 8;
        const int Word = 16;
        if (bytes == 1)
        {
            var packed = BinaryPrimitives.ReadUInt32BigEndian(values);
            var codes = Vector128.Create(
                (int)(packed >> (Byte + Byte + Byte)),
                (int)((packed >> (Byte + Byte)) & byte.MaxValue),
                (int)((packed >> Byte) & byte.MaxValue),
                (int)(packed & byte.MaxValue));
            return Vector128.ConvertToSingle(codes) * (1F / byte.MaxValue);
        }

        var wide = BinaryPrimitives.ReadUInt64BigEndian(values);
        var words = Vector128.Create(
            (int)(wide >> (Word + Word + Word)),
            (int)((wide >> (Word + Word)) & ushort.MaxValue),
            (int)((wide >> Word) & ushort.MaxValue),
            (int)(wide & ushort.MaxValue));
        return Vector128.ConvertToSingle(words) * (1F / ushort.MaxValue);
    }

    /// <summary>Stores only the meaningful channels of a device group.</summary>
    /// <param name="value">The interpolated lanes.</param>
    /// <param name="destination">The exact output slice for this group.</param>
    private static void StoreDeviceGroup(Vector128<float> value, Span<float> destination)
    {
        if (destination.Length == Vector128<float>.Count)
        {
            value.CopyTo(destination);
            return;
        }

        for (var index = 0; index < destination.Length; index++)
        {
            destination[index] = value.GetElement(index);
        }
    }

    /// <summary>Orders two simplex axes by descending fraction.</summary>
    /// <param name="first">The axis that should advance first.</param>
    /// <param name="second">The other axis.</param>
    /// <returns>The axis that should advance second.</returns>
    private static IccLookupAxis Order(ref IccLookupAxis first, IccLookupAxis second)
    {
        if (first.Fraction >= second.Fraction)
        {
            return second;
        }

        var later = first;
        first = second;
        return later;
    }

    /// <summary>Loads a single profile connection space triple without reading outside the node.</summary>
    /// <param name="data">The bounded colour lookup table.</param>
    /// <param name="offset">The start of the node.</param>
    /// <returns>The node in the first three vector lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Load(scoped IccLookupGrid data, int offset)
    {
        var values = data.Values[offset..];
        if (data.Bytes == 1)
        {
            return Vector128.ConvertToSingle(Vector128.Create((int)values[0], values[1], values[ProfileConnectionSpaceChannels - 1], 0)) * (1F / byte.MaxValue);
        }

        const int WordBits = 16;
        var packed = BinaryPrimitives.ReadUInt32BigEndian(values);
        var third = BinaryPrimitives.ReadUInt16BigEndian(values[sizeof(uint)..]);
        var words = Vector128.Create((int)(packed >> WordBits), (int)(packed & ushort.MaxValue), third, 0);
        return Vector128.ConvertToSingle(words) * (1F / ushort.MaxValue);
    }
}
