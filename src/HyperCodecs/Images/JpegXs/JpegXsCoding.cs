// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The transform and entropy coding parameters of a JPEG XS picture.</summary>
/// <param name="Precision">The wavelet precision.</param>
/// <param name="Fractional">The wavelet fractional precision.</param>
/// <param name="SliceMode">The combined slice and packet progression mode.</param>
/// <param name="Transform">The component transform identifier.</param>
/// <param name="Horizontal">The horizontal decomposition count.</param>
/// <param name="Vertical">The vertical decomposition count.</param>
/// <param name="Flags">The packet, quantizer and sign coding flags.</param>
internal readonly record struct JpegXsCoding(
    int Precision,
    int Fractional,
    int SliceMode,
    int Transform,
    int Horizontal,
    int Vertical,
    byte Flags);
