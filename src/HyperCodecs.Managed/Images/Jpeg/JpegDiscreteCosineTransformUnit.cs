// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The location and component packing of a discrete cosine transform coded unit.</summary>
/// <param name="Column">The column in the scan's unit grid.</param>
/// <param name="Row">The row in the scan's unit grid.</param>
/// <param name="Interleaved">Whether the unit covers multiple frame components.</param>
internal readonly record struct JpegDiscreteCosineTransformUnit(int Column, int Row, bool Interleaved);
