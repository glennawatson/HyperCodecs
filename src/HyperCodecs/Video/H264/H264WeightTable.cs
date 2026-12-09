// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HyperCodecs.H264;

/// <summary>The explicit prediction weights of a slice. The table is filled again for each slice that sends weights, so the lists keep their storage.</summary>
[DebuggerDisplay("H264WeightTable: luma denominator {LumaLog2Denominator}")]
internal sealed class H264WeightTable
{
    /// <summary>The weights of reference list 0.</summary>
    private readonly List<H264Weight> _list0 = [];

    /// <summary>The weights of reference list 1.</summary>
    private readonly List<H264Weight> _list1 = [];

    /// <summary>Gets or sets the log2 of the denominator of the luma weights.</summary>
    internal int LumaLog2Denominator { get; set; }

    /// <summary>Gets or sets the log2 of the denominator of the chroma weights.</summary>
    internal int ChromaLog2Denominator { get; set; }

    /// <summary>Gets the weights of reference list 0, which the caller fills.</summary>
    internal List<H264Weight> List0 => _list0;

    /// <summary>Gets the weights of reference list 1, which the caller fills.</summary>
    internal List<H264Weight> List1 => _list1;

    /// <summary>Gets the weights of reference list 0.</summary>
    internal ReadOnlySpan<H264Weight> List0Weights => CollectionsMarshal.AsSpan(_list0);

    /// <summary>Gets the weights of reference list 1.</summary>
    internal ReadOnlySpan<H264Weight> List1Weights => CollectionsMarshal.AsSpan(_list1);

    /// <summary>Empties the table, ready to be filled.</summary>
    internal void Clear()
    {
        _list0.Clear();
        _list1.Clear();
    }

    /// <summary>Makes the table the same as another.</summary>
    /// <param name="source">The table to copy.</param>
    internal void CopyFrom(H264WeightTable source)
    {
        LumaLog2Denominator = source.LumaLog2Denominator;
        ChromaLog2Denominator = source.ChromaLog2Denominator;
        _list0.Clear();
        _list0.AddRange(source.List0Weights);
        _list1.Clear();
        _list1.AddRange(source.List1Weights);
    }
}
