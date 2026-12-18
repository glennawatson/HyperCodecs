// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The sequence and picture parameter sets a picture uses.</summary>
/// <param name="SequenceParameterSet">The sequence parameter set.</param>
/// <param name="PictureParameterSet">The picture parameter set.</param>
[DebuggerDisplay("H265ParameterPair: sequence {SequenceParameterSet.Identifier}, picture {PictureParameterSet.Identifier}")]
internal readonly record struct H265ParameterPair(H265SequenceParameterSet SequenceParameterSet, H265PictureParameterSet PictureParameterSet);
