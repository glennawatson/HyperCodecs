// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>The coefficients of one output RGB channel.</summary>
/// <param name="Y">The luma gain.</param>
/// <param name="Cb">The gain for blue chroma.</param>
/// <param name="Cr">The gain for red chroma.</param>
internal readonly record struct TiffYCbCrColorVectorsChannelFactors(Vector128<float> Y, Vector128<float> Cb, Vector128<float> Cr);
