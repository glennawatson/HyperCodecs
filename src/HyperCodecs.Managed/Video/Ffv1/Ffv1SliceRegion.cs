// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>A slice's rectangle in the configuration grid, not yet projected into sample space.</summary>
/// <param name="Column">The first grid column.</param>
/// <param name="Row">The first grid row.</param>
/// <param name="Columns">The number of columns covered.</param>
/// <param name="Rows">The number of rows covered.</param>
internal readonly record struct Ffv1SliceRegion(int Column, int Row, int Columns, int Rows);
