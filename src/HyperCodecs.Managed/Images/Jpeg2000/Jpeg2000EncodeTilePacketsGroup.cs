// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Locates the raster packets for one resolution of one component.</summary>
/// <param name="Grid">The component's precinct grid, or default when empty.</param>
/// <param name="Spacing">The component sampling before wavelet reduction.</param>
/// <param name="FirstPacket">The first precinct packet in storage.</param>
internal readonly record struct Jpeg2000EncodeTilePacketsGroup(Jpeg2000PrecinctGrid Grid, ImageSize Spacing, int FirstPacket);
