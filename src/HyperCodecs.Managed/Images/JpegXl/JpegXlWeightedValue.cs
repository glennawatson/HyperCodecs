// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>A weighted sample prediction and its decision-tree property.</summary>
/// <param name="Prediction">The predicted sample.</param>
/// <param name="Error">The signed worst neighbouring error.</param>
internal readonly record struct JpegXlWeightedValue(int Prediction, int Error);
