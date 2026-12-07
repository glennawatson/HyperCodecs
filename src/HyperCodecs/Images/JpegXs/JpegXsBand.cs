// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>A JPEG XS subband in a packed coefficient plane.</summary>
/// <param name="X">The coefficient column.</param>
/// <param name="Y">The coefficient row.</param>
/// <param name="Width">The number of coefficient columns.</param>
/// <param name="Height">The number of coefficient rows.</param>
/// <param name="RowsPerPrecinct">The number of rows in each full precinct.</param>
internal readonly record struct JpegXsBand(int X, int Y, int Width, int Height, int RowsPerPrecinct);
