// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Borrows either native sample representation without converting the plane.</summary>
internal readonly ref struct Jpeg2000RowSampleStorage
{
    /// <summary>The 64-bit samples, when selected.</summary>
    private readonly ReadOnlySpan<long> _wide;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000RowSampleStorage"/> struct.</summary>
    /// <param name="samples">The reconstructed samples.</param>
    internal Jpeg2000RowSampleStorage(ReadOnlySpan<int> samples) => Narrow = samples;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000RowSampleStorage"/> struct.</summary>
    /// <param name="samples">The reconstructed samples.</param>
    internal Jpeg2000RowSampleStorage(ReadOnlySpan<long> samples)
    {
        _wide = samples;
        IsWide = true;
    }

    /// <summary>Gets the 32-bit samples, or an empty span in wide mode.</summary>
    internal ReadOnlySpan<int> Narrow { get; }

    /// <summary>Gets whether the view uses 64-bit samples.</summary>
    internal bool IsWide { get; }

    /// <summary>Gets the number of native samples in this view.</summary>
    internal int Length => IsWide ? _wide.Length : Narrow.Length;

    /// <summary>Gets a byte view for checking overlap with the output.</summary>
    internal ReadOnlySpan<byte> Bytes => IsWide ? MemoryMarshal.AsBytes(_wide) : MemoryMarshal.AsBytes(Narrow);

    /// <summary>Gets the signed or unsigned sample at an in-range column.</summary>
    /// <param name="index">The sample position.</param>
    /// <returns>The value at its original precision.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal long Read(int index) => IsWide ? _wide[index] : Narrow[index];

    /// <summary>Gets a view of a contiguous part of the samples.</summary>
    /// <param name="offset">The first sample.</param>
    /// <param name="length">The number of samples.</param>
    /// <returns>The selected part, without a copy.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Jpeg2000RowSampleStorage Slice(int offset, int length) => IsWide ? new(_wide.Slice(offset, length)) : new(Narrow.Slice(offset, length));
}
