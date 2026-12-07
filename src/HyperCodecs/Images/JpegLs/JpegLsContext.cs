// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>The adaptive residual statistics of one JPEG-LS context.</summary>
/// <param name="Magnitude">The sum of absolute residuals, A.</param>
/// <param name="Count">The scaled visit count, N.</param>
/// <param name="Bias">The signed residual bias, B.</param>
/// <param name="Correction">The prediction correction, C.</param>
/// <param name="Negative">The number of negative run interruptions, Nn.</param>
internal readonly record struct JpegLsContext(int Magnitude, int Count, int Bias, int Correction, int Negative);
