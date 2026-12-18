// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Describes the selected image plane.</summary>
/// <param name="Size">The plane dimensions in FITS axis order.</param>
/// <param name="SampleType">The exact representation of the stored sample bits.</param>
/// <param name="Scaling">The header calibration.</param>
/// <param name="HeaderDataUnitIndex">The zero-based header and data unit index.</param>
/// <param name="PlaneCount">The number of planes in the same array.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height}, {SampleType}, header data unit {HeaderDataUnitIndex} ({PlaneCount} planes)")]
public readonly record struct FitsImageInformation(ImageSize Size, FitsSampleType SampleType, FitsScaling Scaling, int HeaderDataUnitIndex, int PlaneCount);
