// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>Views the contiguous syntax context lines along one side of a coded block.</summary>
/// <param name="storage">The storage backing all context lines.</param>
/// <param name="cells">The length of the line in mode-info cells.</param>
internal readonly ref struct Vp9NeighborContext(Span<byte> storage, int cells)
{
    /// <summary>The index of the Cr plane.</summary>
    internal const int ChromaRedPlane = 2;

    /// <summary>The number of chroma planes.</summary>
    internal const int ChromaPlanes = 2;

    /// <summary>The offset of the luma coefficient line in cells.</summary>
    private const int LumaOffset = 4;

    /// <summary>The offset of the chroma coefficient lines in cells.</summary>
    private const int ChromaOffset = 6;

    /// <summary>The range of context samples along this neighbor.</summary>
    private readonly Span<byte> _storage = storage;

    /// <summary>The length of the line in mode-info cells.</summary>
    private readonly int _cells = cells;

    /// <summary>Gets the partition contexts.</summary>
    internal Span<byte> Partitions => _storage[.._cells];

    /// <summary>Gets the skip contexts.</summary>
    internal Span<byte> Skips => _storage.Slice(_cells, _cells);

    /// <summary>Gets the luma mode neighbors at 4x4 granularity.</summary>
    internal Span<byte> Modes => _storage.Slice(_cells << 1, _cells << 1);

    /// <summary>Computes the bytes in a neighbor line for the current axis's subsampling.</summary>
    /// <param name="cells">The number of mode-info cells.</param>
    /// <param name="chromaShift">The subsampling shift along the line.</param>
    /// <returns>The total bytes for all context types.</returns>
    internal static int ByteCount(int cells, int chromaShift) => cells * (ChromaOffset + (ChromaPlanes << (1 - chromaShift)));

    /// <summary>Gets the nonzero context of each transform for one coded plane.</summary>
    /// <param name="plane">The luma, Cb, or Cr plane index.</param>
    /// <param name="transformShift">The log base 2 of transforms per mode-info cell.</param>
    /// <returns>The neighboring transform flags.</returns>
    internal Span<byte> Nonzero(int plane, int transformShift)
    {
        var count = _cells << transformShift;
        var offset = plane == 0 ? _cells * LumaOffset : (_cells * ChromaOffset) + ((plane - 1) * count);
        return _storage.Slice(offset, count);
    }
}
