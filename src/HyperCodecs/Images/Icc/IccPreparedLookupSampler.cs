// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>
/// Interpolates a prepared sRGB grid. The tetrahedron is chosen with comparisons that compile to conditional moves, and every
/// sample reads the same number of nodes, so the cost does not depend on the pixel values.
/// </summary>
internal static class IccPreparedLookupSampler
{
    /// <summary>Interpolates along one axis.</summary>
    /// <param name="nodes">The first float of the grid.</param>
    /// <param name="cell">The axis cell.</param>
    /// <returns>The interpolated codes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> Line(ref float nodes, IccLookupByteCell cell)
    {
        var low = Load(ref nodes, cell.Offset);
        return low + ((Load(ref nodes, cell.Offset + cell.Axis.Stride) - low) * cell.Axis.Fraction);
    }

    /// <summary>Interpolates two axes bilinearly.</summary>
    /// <param name="nodes">The first float of the grid.</param>
    /// <param name="first">The outer axis cell.</param>
    /// <param name="second">The inner axis cell.</param>
    /// <returns>The interpolated codes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> Plane(ref float nodes, IccLookupByteCell first, IccLookupByteCell second)
    {
        var node = first.Offset + second.Offset;
        var stride = second.Axis.Stride;
        var near = Load(ref nodes, node);
        var nearEnd = Load(ref nodes, node + stride);
        var far = Load(ref nodes, node + first.Axis.Stride);
        var farEnd = Load(ref nodes, node + first.Axis.Stride + stride);
        var low = near + ((nearEnd - near) * second.Axis.Fraction);
        var high = far + ((farEnd - far) * second.Axis.Fraction);
        return low + ((high - low) * first.Axis.Fraction);
    }

    /// <summary>Interpolates three axes over the tetrahedron that contains the point.</summary>
    /// <param name="nodes">The first float of the grid.</param>
    /// <param name="first">The first axis cell.</param>
    /// <param name="second">The second axis cell.</param>
    /// <param name="third">The third axis cell.</param>
    /// <returns>The interpolated codes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> Tetrahedron(ref float nodes, IccLookupByteCell first, IccLookupByteCell second, IccLookupByteCell third) =>
        Tetrahedron(ref nodes, first.Offset + second.Offset + third.Offset, first.Axis, second.Axis, third.Axis);

    /// <summary>Interpolates four axes: two tetrahedra blended along the first axis.</summary>
    /// <param name="nodes">The first float of the grid.</param>
    /// <param name="cells">The first cell table.</param>
    /// <param name="pixel">The pixel's four device bytes.</param>
    /// <returns>The interpolated codes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> FourAxes(ref float nodes, ref IccLookupByteCell cells, ReadOnlySpan<byte> pixel)
    {
        const int Domain = IccLookupColorLookupTable.ByteDomain;
        const int Third = 2;
        const int Fourth = 3;
        var outer = Unsafe.Add(ref cells, pixel[0]);
        var first = Unsafe.Add(ref cells, Domain + pixel[1]);
        var second = Unsafe.Add(ref cells, (Third * Domain) + pixel[Third]);
        var third = Unsafe.Add(ref cells, (Fourth * Domain) + pixel[Fourth]);
        var node = outer.Offset + first.Offset + second.Offset + third.Offset;
        var low = Tetrahedron(ref nodes, node, first.Axis, second.Axis, third.Axis);
        var high = Tetrahedron(ref nodes, node + outer.Axis.Stride, first.Axis, second.Axis, third.Axis);
        return low + ((high - low) * outer.Axis.Fraction);
    }

    /// <summary>Walks from the cell's origin along the axes in order of decreasing fraction.</summary>
    /// <param name="nodes">The first float of the grid.</param>
    /// <param name="node">The cell's origin.</param>
    /// <param name="a">The first axis.</param>
    /// <param name="b">The second axis.</param>
    /// <param name="c">The third axis.</param>
    /// <returns>The interpolated codes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Tetrahedron(ref float nodes, int node, IccLookupAxis a, IccLookupAxis b, IccLookupAxis c)
    {
        // Each comparison becomes 0 or 1 and selects strides by multiplication, so no branch depends on the pixel. Ties pick
        // one fixed order, so the largest and smallest axes always differ and the walk visits each axis once.
        var ab = a.Fraction >= b.Fraction ? 1 : 0;
        var ac = a.Fraction >= c.Fraction ? 1 : 0;
        var bc = b.Fraction >= c.Fraction ? 1 : 0;
        var firstAxisLeads = ab & ac;
        var secondAxisLeads = (1 - ab) & bc;
        var firstAxisTrails = (1 - ab) & (1 - ac);
        var secondAxisTrails = ab & (1 - bc);
        var firstStride = (firstAxisLeads * a.Stride) + (secondAxisLeads * b.Stride) + ((1 - firstAxisLeads - secondAxisLeads) * c.Stride);
        var lastStride = (firstAxisTrails * a.Stride) + (secondAxisTrails * b.Stride) + ((1 - firstAxisTrails - secondAxisTrails) * c.Stride);

        // Fractions are never NaN or negative zero, so the native forms are exact here, and they compile to one instruction
        // where the IEEE forms branch on CPUs without AVX-512.
        var largest = float.MaxNative(a.Fraction, float.MaxNative(b.Fraction, c.Fraction));
        var smallest = float.MinNative(a.Fraction, float.MinNative(b.Fraction, c.Fraction));
        var middle = a.Fraction + b.Fraction + c.Fraction - largest - smallest;
        var all = a.Stride + b.Stride + c.Stride;
        var origin = Load(ref nodes, node);
        var alongFirst = Load(ref nodes, node + firstStride);
        var alongSecond = Load(ref nodes, node + all - lastStride);
        var far = Load(ref nodes, node + all);
        return origin + ((alongFirst - origin) * largest) + ((alongSecond - alongFirst) * middle) + ((far - alongSecond) * smallest);
    }

    /// <summary>Loads one node's four floats.</summary>
    /// <param name="nodes">The first float of the grid.</param>
    /// <param name="offset">The node's first float.</param>
    /// <returns>The node.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Load(ref float nodes, int offset) => Vector128.LoadUnsafe(ref nodes, (nuint)offset);
}
