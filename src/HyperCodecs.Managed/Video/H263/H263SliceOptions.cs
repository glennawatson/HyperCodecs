// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Video.H263;

/// <summary>Controls how the H.263 encoder divides each picture into Annex K slices.</summary>
/// <param name="MacroblocksPerSlice">The maximum macroblocks in each slice, or zero to use ordinary groups.</param>
/// <param name="ColumnsPerSlice">The maximum width of a rectangular slice in macroblocks, or zero for free-running slices.</param>
/// <param name="UseArbitraryOrder">Whether to signal arbitrary ordering and write slices in reverse address order.</param>
[DebuggerDisplay("{MacroblocksPerSlice} macroblocks, {ColumnsPerSlice} columns, reverse order {UseArbitraryOrder}")]
public readonly record struct H263SliceOptions(int MacroblocksPerSlice, int ColumnsPerSlice, bool UseArbitraryOrder)
{
    /// <summary>Gets the submode bits to signal in the extended picture header.</summary>
    internal H263SliceMode Mode
    {
        get
        {
            if (MacroblocksPerSlice == 0)
            {
                return H263SliceMode.None;
            }

            var shape = ColumnsPerSlice == 0 ? H263SliceMode.None : H263SliceMode.Rectangular;
            var order = UseArbitraryOrder ? H263SliceMode.ArbitraryOrder : H263SliceMode.None;
            return H263SliceMode.Enabled | shape | order;
        }
    }
}
