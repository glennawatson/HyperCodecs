// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Locates each component's marker in a single header scope.</summary>
/// <param name="Lower">The offsets for components zero through fifteen.</param>
/// <param name="Upper">The offsets for components sixteen through thirty-one.</param>
/// <param name="Declared">One bit for each component with a marker.</param>
internal readonly record struct Jpeg2000ComponentOffsets(Vector512<int> Lower, Vector512<int> Upper, uint Declared)
{
    /// <summary>Gets the indexed table for a header with more than 32 components.</summary>
    internal Memory<int> Extended { get; init; }

    /// <summary>Gets the main-header table inherited by a tile with local overrides.</summary>
    internal ReadOnlyMemory<int> Defaults { get; init; }

    /// <summary>Gets whether this scope has no component overrides.</summary>
    internal bool IsEmpty => Declared == 0;

    /// <summary>Finds the marker for a previously validated component.</summary>
    /// <param name="index">The component index.</param>
    /// <returns>The marker length-field offset, or zero if absent.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Get(int index)
    {
        if (!Extended.IsEmpty)
        {
            var value = Extended.Span[index];
            return value != 0 || Defaults.IsEmpty ? value : Defaults.Span[index];
        }

        if (Declared == 0)
        {
            return 0;
        }

        return index < Vector512<int>.Count ? Lower.GetElement(index) : Upper.GetElement(index - Vector512<int>.Count);
    }

    /// <summary>Records a COC or QCC marker, rejecting duplicate component declarations (T.800 A.6.2 and A.6.5).</summary>
    /// <param name="segment">The bounded marker payload, beginning with the component index.</param>
    /// <param name="offset">The marker length-field offset.</param>
    /// <param name="components">The component count from SIZ.</param>
    /// <returns>The updated component offsets.</returns>
    /// <exception cref="InvalidDataException">The component is missing, out of range or duplicated.</exception>
    internal Jpeg2000ComponentOffsets Add(ReadOnlySpan<byte> segment, int offset, int components)
    {
        var width = Jpeg2000ComponentTables.IndexBytes(components);
        if (segment.Length <= width)
        {
            throw new InvalidDataException("Truncated JPEG 2000 component marker.");
        }

        var index = Jpeg2000ComponentTables.ReadIndex(segment, width);
        if (index >= components || Get(index) != 0)
        {
            throw new InvalidDataException("Invalid or duplicate JPEG 2000 component marker.");
        }

        if (!Extended.IsEmpty)
        {
            Extended.Span[index] = offset;
            return this with { Declared = 1 };
        }

        var bits = Declared | (1U << index);
        return index < Vector512<int>.Count
            ? new(Lower.WithElement(index, offset), Upper, bits)
            : new(Lower, Upper.WithElement(index - Vector512<int>.Count, offset), bits);
    }

    /// <summary>Retains inherited markers only for components with no local override.</summary>
    /// <param name="defaults">The surviving main-header markers.</param>
    /// <returns>The effective component offsets.</returns>
    internal Jpeg2000ComponentOffsets Inherit(in Jpeg2000ComponentOffsets defaults)
    {
        if (IsEmpty)
        {
            return defaults;
        }

        if (!Extended.IsEmpty)
        {
            return this with { Defaults = defaults.Extended };
        }

        return defaults.IsEmpty
            ? this
            : new(
                Vector512.ConditionalSelect(Vector512.Equals(Lower, Vector512<int>.Zero), defaults.Lower, Lower),
                Vector512.ConditionalSelect(Vector512.Equals(Upper, Vector512<int>.Zero), defaults.Upper, Upper),
                Declared | defaults.Declared);
    }
}
