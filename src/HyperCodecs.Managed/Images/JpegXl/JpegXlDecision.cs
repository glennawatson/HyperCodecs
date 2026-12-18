// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>A JPEG XL prediction tree decision or leaf.</summary>
/// <param name="Child">The first child of a decision, or zero for a leaf.</param>
/// <param name="Property">The sample property tested by a decision.</param>
/// <param name="Threshold">The threshold used by a decision.</param>
/// <param name="Leaf">The parameters of a leaf.</param>
internal readonly record struct JpegXlDecision(int Child, JpegXlProperty Property, int Threshold, JpegXlPrediction Leaf);
