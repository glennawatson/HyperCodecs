// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The entropy and quantizer parameters for one JPEG XS coefficient group.</summary>
/// <param name="Truncation">The number of low bit planes omitted.</param>
/// <param name="Fractional">The wavelet fractional precision.</param>
/// <param name="Raw">Whether bit-plane counts use raw coding.</param>
/// <param name="Significance">Whether significance flags are present.</param>
/// <param name="SeparateSigns">Whether signs use their own subpacket.</param>
/// <param name="Uniform">Whether quantization is uniform.</param>
internal readonly record struct JpegXsGroupCoding(int Truncation, int Fractional, bool Raw, bool Significance, bool SeparateSigns, bool Uniform);
