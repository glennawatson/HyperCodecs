// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds unsigned exponent residuals for a horizontal pair of quads.</summary>
/// <param name="First">The residual of the left quad.</param>
/// <param name="Second">The residual of the right quad, or zero at the edge.</param>
internal readonly record struct Jpeg2000HighThroughputResidualsPair(int First, int Second);
