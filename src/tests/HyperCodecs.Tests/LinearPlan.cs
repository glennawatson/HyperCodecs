// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The predictor of a linear subframe a test writes.</summary>
/// <param name="WarmUp">The samples the predictor starts from, one for each coefficient.</param>
/// <param name="Precision">The bits of each coefficient, 1 to 16; 16 is not allowed by the format.</param>
/// <param name="Shift">The right shift of the predicted sum; a negative shift is not allowed by the format.</param>
/// <param name="Coefficients">The weights, the nearest sample first.</param>
public sealed record LinearPlan(long[] WarmUp, int Precision, int Shift, int[] Coefficients);
