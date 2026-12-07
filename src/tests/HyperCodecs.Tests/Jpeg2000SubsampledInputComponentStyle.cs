// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The COC options to use instead of the default coding for one component.</summary>
/// <param name="Index">The component index.</param>
/// <param name="Levels">The component's decomposition count.</param>
/// <param name="PrecinctExponent">The component's packed precinct exponents.</param>
/// <param name="QuantizationStep">The irreversible quantization step, or zero for lossless coding.</param>
internal readonly record struct Jpeg2000SubsampledInputComponentStyle(byte Index, int Levels, byte PrecinctExponent, float QuantizationStep);
