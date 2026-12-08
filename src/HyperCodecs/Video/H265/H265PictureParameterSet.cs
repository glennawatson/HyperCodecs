// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>A picture parameter set: the settings that can change from picture to picture.</summary>
/// <param name="Identifier">The set's number.</param>
/// <param name="SequenceParameterSetIdentifier">The number of the sequence parameter set it belongs to.</param>
/// <param name="Flags">The on or off settings.</param>
/// <param name="ExtraSliceHeaderBits">The reserved bits at the start of a slice header.</param>
/// <param name="NumberReferenceIndexL0Default">The default number of reference pictures in list 0.</param>
/// <param name="NumberReferenceIndexL1Default">The default number of reference pictures in list 1.</param>
/// <param name="Quantization">The quantiser settings.</param>
/// <param name="Tiles">The tile layout.</param>
/// <param name="Deblocking">The deblocking filter settings.</param>
/// <param name="Scaling">The quantisation matrices, or <see langword="null"/> to use those of the sequence parameter set.</param>
/// <param name="Log2ParallelMergeLevel">The base 2 logarithm of the size of the area that shares merge candidates.</param>
/// <param name="Range">The range extension settings.</param>
[DebuggerDisplay("H265PictureParameterSet: {Identifier} for sequence set {SequenceParameterSetIdentifier}")]
internal sealed record H265PictureParameterSet(
    int Identifier,
    int SequenceParameterSetIdentifier,
    H265PictureParameterSetFlags Flags,
    int ExtraSliceHeaderBits,
    int NumberReferenceIndexL0Default,
    int NumberReferenceIndexL1Default,
    H265PictureParameterSetQuantization Quantization,
    H265TileSpec Tiles,
    H265PictureParameterSetDeblocking Deblocking,
    H265ScalingLists? Scaling,
    int Log2ParallelMergeLevel,
    H265PictureParameterSetRange Range);
