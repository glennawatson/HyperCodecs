// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The part of a TIFF strip or tile that contributes pixels.</summary>
/// <param name="X">The leftmost visible column.</param>
/// <param name="Y">The first visible row.</param>
/// <param name="Width">The visible columns.</param>
/// <param name="Height">The visible rows.</param>
/// <param name="StoredRows">The encoded row count, including tile padding.</param>
internal readonly record struct TiffSegmentRectangle(int X, int Y, int Width, int Height, int StoredRows);
