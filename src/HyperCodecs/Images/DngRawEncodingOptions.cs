// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Describes unsigned sensor samples and their calibration for a raw Digital Negative.</summary>
/// <param name="Size">The active sensor dimensions. The samples must exclude masked borders.</param>
/// <param name="BitsPerSample">The stored precision, from 8 through 16 bits.</param>
/// <param name="UniqueCameraModel">The nonempty printable ASCII camera model, without a trailing null.</param>
/// <param name="ColorMatrix1">An invertible 3 × 3 matrix, supplied as nine signed fractions in row order, that maps XYZ to camera red-green-blue.</param>
/// <param name="CalibrationIlluminant">The illuminant for the supplied color matrix.</param>
/// <param name="BlackLevel">The uniform camera black code across all planes.</param>
/// <param name="WhiteLevel">The uniform saturation code across all planes, greater than the black code.</param>
/// <param name="Orientation">The TIFF orientation code, from 1 through 8. The writer does not rotate samples.</param>
[DebuggerDisplay("{UniqueCameraModel,nq}, {Size.Width} x {Size.Height}, {BitsPerSample} bits/sample")]
public sealed record DngRawEncodingOptions(
    ImageSize Size,
    int BitsPerSample,
    string UniqueCameraModel,
    ReadOnlyMemory<DngSignedRational> ColorMatrix1,
    DngCalibrationIlluminant CalibrationIlluminant,
    ushort BlackLevel,
    ushort WhiteLevel,
    int Orientation);
