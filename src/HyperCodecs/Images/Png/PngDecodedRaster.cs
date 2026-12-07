// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>The layout and colour key used to expand the PNG's scanlines.</summary>
/// <param name="Header">The validated PNG layout.</param>
/// <param name="Stride">The distance between destination row starts in samples.</param>
/// <param name="Key">The optional original-precision transparency key.</param>
/// <param name="Mode">How the samples affect the destination.</param>
/// <param name="PaletteEntries">The number of palette indices allowed before expansion or copying.</param>
internal readonly record struct PngDecodedRaster(PngHeader Header, int Stride, long Key, PngRowMode Mode, int PaletteEntries);
