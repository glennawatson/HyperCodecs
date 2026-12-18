// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The integer part of a motion-compensated prediction region.</summary>
/// <param name="SourceOffset">The first integer source sample.</param>
/// <param name="DestinationOffset">The first predicted sample.</param>
/// <param name="Stride">The distance between rows on the selected lattice.</param>
/// <param name="ColumnCount">The number of predicted columns.</param>
/// <param name="RowCount">The number of predicted rows.</param>
/// <param name="HalfX">One if the motion lies between source columns.</param>
/// <param name="HalfY">One if the motion lies between source rows.</param>
internal readonly record struct MpegVideoPredictionBlock(int SourceOffset, int DestinationOffset, int Stride, int ColumnCount, int RowCount, int HalfX, int HalfY);
