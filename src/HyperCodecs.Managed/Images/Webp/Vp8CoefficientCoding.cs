// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Selects a VP8 coefficient plane and its two quantizers.</summary>
/// <param name="Plane">The VP8 probability table plane.</param>
/// <param name="ConstantCoefficientQuantizer">The multiplier for the first transform coefficient.</param>
/// <param name="RemainingCoefficientQuantizer">The multiplier for the other transform coefficients.</param>
internal readonly record struct Vp8CoefficientCoding(int Plane, int ConstantCoefficientQuantizer, int RemainingCoefficientQuantizer);
