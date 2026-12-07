// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp9;

/// <summary>The plane rectangle and clipping bounds in units of 4x4 transforms.</summary>
/// <param name="Block">The nominal start and extent of the block.</param>
/// <param name="Stride">The padded width of one sample row.</param>
/// <param name="Width">The number of transforms within the plane horizontally.</param>
/// <param name="Height">The number of transforms within the plane vertically.</param>
/// <param name="TileStart">The transform column where left neighbors become available.</param>
/// <param name="LeftMask">The mask wrapping coefficient context rows to one superblock.</param>
internal readonly record struct Vp9PlaneBlock(Vp9Block Block, int Stride, int Width, int Height, int TileStart, int LeftMask);
