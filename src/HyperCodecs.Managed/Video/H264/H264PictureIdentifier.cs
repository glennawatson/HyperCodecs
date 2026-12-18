// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>The part of a slice header that names the picture the slice belongs to.</summary>
/// <param name="FrameNumber">The frame number.</param>
/// <param name="FieldPicture">Whether the slice is part of a field.</param>
/// <param name="BottomField">Whether the field is the bottom field.</param>
/// <param name="InstantaneousDecodingRefreshPictureIdentifier">The number that tells IDR pictures in a row apart.</param>
/// <param name="PictureOrderCountLeastSignificantBits">The coded low bits of the picture order count.</param>
/// <param name="DeltaPictureOrderCountBottom">The offset of the bottom field's picture order count in a frame.</param>
/// <param name="DeltaPictureOrderCount0">The first offset of the picture order count, for type 1.</param>
/// <param name="DeltaPictureOrderCount1">The second offset of the picture order count, for type 1.</param>
/// <param name="RedundantPictureCount">0 for a primary coded picture, more for a redundant copy of it.</param>
/// <param name="ColourPlaneIdentifier">The colour plane a slice codes when the colour planes are coded separately, otherwise 0.</param>
[DebuggerDisplay("H264PictureIdentifier: {FrameNumber}, {FieldPicture}")]
public readonly record struct H264PictureIdentifier(
    int FrameNumber,
    bool FieldPicture,
    bool BottomField,
    int InstantaneousDecodingRefreshPictureIdentifier,
    int PictureOrderCountLeastSignificantBits,
    int DeltaPictureOrderCountBottom,
    int DeltaPictureOrderCount0,
    int DeltaPictureOrderCount1,
    int RedundantPictureCount,
    int ColourPlaneIdentifier);
