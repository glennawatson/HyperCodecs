// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The exact byte extent and metadata of one plane.</summary>
/// <param name="Information">The selected array metadata.</param>
/// <param name="Offset">The plane's offset in the file.</param>
/// <param name="Length">The byte length of the plane.</param>
/// <param name="Tiles">The tiled storage description, or null for contiguous samples.</param>
internal readonly record struct FitsLayout(FitsImageInformation Information, int Offset, int Length, FitsTileLayout? Tiles);
