// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The position and geometry of a lossless scan unit.</summary>
/// <param name="Column">The unit's zero-based column.</param>
/// <param name="Row">The unit's zero-based row.</param>
/// <param name="Columns">The number of units in each row.</param>
/// <param name="Interleaved">Whether the unit contains samples from multiple components.</param>
/// <param name="FirstRow">Whether prediction has reset on this unit's row.</param>
internal readonly record struct JpegLosslessUnit(int Column, int Row, int Columns, bool Interleaved, bool FirstRow);
