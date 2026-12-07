// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The packet at the head of a resolution's raster traversal.</summary>
/// <param name="Position">The row and column packed in unsigned reference-grid order.</param>
/// <param name="Column">The precinct column, or negative one after the last packet.</param>
/// <param name="Row">The precinct row.</param>
/// <param name="Component">The component index.</param>
internal readonly record struct Jpeg2000PositionOrderCursor(ulong Position, int Column, int Row, int Component);
