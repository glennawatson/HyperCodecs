// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The entropy context and prediction parameters of a Modular tree leaf.</summary>
/// <param name="Context">The context used to decode residuals.</param>
/// <param name="Predictor">The predictor of the current sample.</param>
/// <param name="Offset">The prediction offset.</param>
/// <param name="Multiplier">The residual multiplier.</param>
internal readonly record struct JpegXlPrediction(int Context, JpegXlPredictor Predictor, int Offset, uint Multiplier);
