// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The image metadata and framing of one FITS header and data unit.</summary>
/// <param name="Shape">The stored array shape.</param>
/// <param name="Type">The on-disk sample type.</param>
/// <param name="Scaling">The image calibration.</param>
/// <param name="Offset">The start of the data field.</param>
/// <param name="NextOffset">The start of the next header data unit or end of file.</param>
/// <param name="HasImage">Whether this header data unit contains an uncompressed image.</param>
/// <param name="Table">The stored table and heap extents for a tiled image.</param>
internal readonly record struct FitsHeaderDataUnit(FitsShape Shape, FitsSampleType Type, FitsScaling Scaling, int Offset, int NextOffset, bool HasImage, FitsTileTable? Table);
