// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>What the hardware needs to decode a picture. The decoder makes one for each picture; it holds only references.</summary>
/// <param name="Picture">The picture being decoded.</param>
/// <param name="SequenceParameterSet">The sequence parameter set.</param>
/// <param name="PictureParameterSet">The picture parameter set.</param>
/// <param name="References">The reference picture set of the picture.</param>
/// <param name="Buffer">The pictures in the decoded picture buffer.</param>
/// <param name="Slices">The slice segments of the picture.</param>
/// <param name="Bytes">The NAL units of the segments, one after the other.</param>
[DebuggerDisplay("H265HardwarePicture: picture order count {Picture.PictureOrderCount}, {Slices.Count} slices")]
internal readonly record struct H265HardwarePicture(
    H265Picture Picture,
    H265SequenceParameterSet SequenceParameterSet,
    H265PictureParameterSet PictureParameterSet,
    H265ReferencePictureSet References,
    List<H265Picture> Buffer,
    List<H265HardwareSlice> Slices,
    ReadOnlyMemory<byte> Bytes);
