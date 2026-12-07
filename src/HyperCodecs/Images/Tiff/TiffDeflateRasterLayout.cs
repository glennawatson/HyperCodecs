// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The geometry needed to predict and compress strips.</summary>
/// <param name="RowBytes">The uncompressed row size.</param>
/// <param name="StripBytes">The uncompressed size of a complete strip.</param>
/// <param name="Alignment">The required power-of-two strip alignment.</param>
internal readonly record struct TiffDeflateRasterLayout(int RowBytes, int StripBytes, int Alignment);
