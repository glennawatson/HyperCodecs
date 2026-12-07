// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>The generated tile grid and locations of the first two SOT markers.</summary>
/// <param name="Data">The raw codestream.</param>
/// <param name="Size">The full output dimensions.</param>
/// <param name="TileSize">The dimensions of a tile.</param>
/// <param name="FirstTile">The first SOT marker position.</param>
/// <param name="SecondTile">The second SOT marker position.</param>
internal readonly record struct Jpeg2000TileInputSample(byte[] Data, ImageSize Size, ImageSize TileSize, int FirstTile, int SecondTile);
