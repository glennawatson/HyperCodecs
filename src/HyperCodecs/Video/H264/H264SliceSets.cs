// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The parameter sets a slice uses.</summary>
/// <param name="SequenceParameterSet">The sequence parameter set.</param>
/// <param name="PictureParameterSet">The picture parameter set.</param>
internal readonly record struct H264SliceSets(H264SequenceParameterSet SequenceParameterSet, H264PictureParameterSet PictureParameterSet);
