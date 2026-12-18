// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The integer location and fractional weights of a resampled reference point.</summary>
/// <param name="Left">The left column of the reference neighborhood.</param>
/// <param name="Top">The upper row of the reference neighborhood.</param>
/// <param name="RightWeight">The weight of the neighborhood's right column.</param>
/// <param name="BottomWeight">The weight of the neighborhood's lower row.</param>
internal readonly record struct H263WarpSamplePosition(int Left, int Top, int RightWeight, int BottomWeight);
