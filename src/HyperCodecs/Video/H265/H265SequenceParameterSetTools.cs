// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The coding tools a sequence parameter set switches on.</summary>
/// <param name="AsymmetricMotionPartitionEnabled">Whether inter blocks may split into uneven halves and quarters.</param>
/// <param name="SampleAdaptiveOffsetEnabled">Whether sample adaptive offset may be applied.</param>
/// <param name="StrongIntraSmoothing">Whether large intra blocks use the strong smoothing filter.</param>
/// <param name="TemporalMotionVectorPredictorEnabled">Whether motion vector prediction may use the co-located picture.</param>
internal readonly record struct H265SequenceParameterSetTools(
    bool AsymmetricMotionPartitionEnabled,
    bool SampleAdaptiveOffsetEnabled,
    bool StrongIntraSmoothing,
    bool TemporalMotionVectorPredictorEnabled);
