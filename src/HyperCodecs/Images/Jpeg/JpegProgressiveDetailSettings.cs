// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Controls a non-interleaved detail scan.</summary>
/// <param name="Band">The selected zigzag coefficients.</param>
/// <param name="Interval">The restart interval in single blocks.</param>
/// <param name="RunLimit">The greatest end-of-band run supported by the tables.</param>
internal readonly record struct JpegProgressiveDetailSettings(JpegEncoderBand Band, int Interval, int RunLimit);
