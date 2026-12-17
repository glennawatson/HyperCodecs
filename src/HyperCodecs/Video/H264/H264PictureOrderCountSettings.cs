// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>How a sequence works out the picture order count of its pictures.</summary>
/// <param name="Type">The picture order count type: 0 codes the low bits of the count, 1 derives it from the frame number and a cycle of offsets, 2 follows the decoding order.</param>
/// <param name="Log2MaxLeastSignificantBits">For type 0, the bits of the coded low part of the count.</param>
/// <param name="DeltaAlwaysZero">For type 1, whether the slice headers carry no offsets.</param>
/// <param name="OffsetForNonReference">For type 1, the offset of a picture nothing refers to.</param>
/// <param name="OffsetForTopToBottom">For type 1, the offset from the top field to the bottom field.</param>
/// <param name="OffsetForReferenceFrame">For type 1, the offsets of the cycle of reference frames.</param>
[DebuggerDisplay("H264PictureOrderCountSettings: {Type}, {Log2MaxLeastSignificantBits}")]
public sealed record H264PictureOrderCountSettings(
    int Type,
    int Log2MaxLeastSignificantBits,
    bool DeltaAlwaysZero,
    int OffsetForNonReference,
    int OffsetForTopToBottom,
    int[] OffsetForReferenceFrame);
