// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>The coefficients of one output red-green-blue channel.</summary>
/// <param name="Y">The luma gain.</param>
/// <param name="ChromaBlue">The gain for blue chroma.</param>
/// <param name="ChromaRed">The gain for red chroma.</param>
internal readonly record struct TiffLumaChromaColorVectorsChannelFactors(Vector128<float> Y, Vector128<float> ChromaBlue, Vector128<float> ChromaRed);
