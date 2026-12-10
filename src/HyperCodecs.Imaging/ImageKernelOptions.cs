// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>How a convolution's weighted sums become pixels.</summary>
/// <param name="Divisor">The number each sum is divided by; 0 means the sum of the weights, or 1 when they sum to 0.</param>
/// <param name="Bias">The amount added after dividing, as a fraction of the channel range.</param>
/// <param name="PreserveAlpha">Whether only the straight colour is convolved and alpha is kept.</param>
[DebuggerDisplay("ImageKernelOptions divisor {Divisor} bias {Bias} preserve alpha {PreserveAlpha}")]
public readonly record struct ImageKernelOptions(float Divisor, float Bias, bool PreserveAlpha);
