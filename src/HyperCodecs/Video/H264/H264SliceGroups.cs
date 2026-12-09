// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>How a picture parameter set splits the macroblocks of a picture into slice groups (flexible macroblock ordering).</summary>
/// <param name="Count">The number of slice groups, from 2 to 8.</param>
/// <param name="MapType">The slice group map type, from 0 to 6.</param>
/// <param name="RunLengths">For map type 0, the number of map units each slice group takes in turn.</param>
/// <param name="TopLeft">For map type 2, the first map unit of the rectangle of each slice group but the last.</param>
/// <param name="BottomRight">For map type 2, the last map unit of the rectangle of each slice group but the last.</param>
/// <param name="ChangeDirection">For map types 3 to 5, whether the growing slice group runs against the usual direction.</param>
/// <param name="ChangeRate">For map types 3 to 5, how many map units the slice group changes by for each step of the slice group change cycle.</param>
/// <param name="Identifiers">For map type 6, the slice group of each map unit.</param>
[DebuggerDisplay("H264SliceGroups: {Count} groups, map type {MapType}")]
internal sealed record H264SliceGroups(
    int Count,
    int MapType,
    int[] RunLengths,
    int[] TopLeft,
    int[] BottomRight,
    bool ChangeDirection,
    int ChangeRate,
    int[] Identifiers);
