// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs;

/// <summary>Controls the dimensions and quantization of a progressive ProRes 4:2:2 frame.</summary>
/// <param name="Width">The displayed width in luma samples, from 1 through 65,535.</param>
/// <param name="Height">The displayed height in lines, from 1 through 65,535.</param>
/// <param name="QuantizationIndex">The SMPTE RDD 36 quantization index from 1 through 224. A higher value retains less detail.</param>
[System.Diagnostics.DebuggerDisplay("ProResEncodingOptions: {ToString(),nq}")]
public readonly record struct ProResEncodingOptions(int Width, int Height, int QuantizationIndex);
