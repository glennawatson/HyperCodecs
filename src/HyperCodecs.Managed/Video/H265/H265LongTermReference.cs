// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>A long-term reference picture named by a slice header.</summary>
/// <param name="PictureOrderCountLeastSignificantBits">The low bits of the picture's order count.</param>
/// <param name="Used">Whether the current picture refers to it.</param>
/// <param name="MostSignificantBitsPresent">Whether the high bits of the order count are given.</param>
/// <param name="DeltaPictureOrderCountMostSignificantBitsCycle">How many cycles of the low bits the picture is behind the current one, summed over the entries before it.</param>
internal readonly record struct H265LongTermReference(int PictureOrderCountLeastSignificantBits, bool Used, bool MostSignificantBitsPresent, int DeltaPictureOrderCountMostSignificantBitsCycle);
