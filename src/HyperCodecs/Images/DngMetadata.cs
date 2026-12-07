// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Identifies a Digital Negative file and its main images.</summary>
/// <param name="Version">The writing specification version.</param>
/// <param name="BackwardVersion">The oldest specification version that can read the file.</param>
/// <param name="UniqueCameraModel">The non-localized camera model.</param>
/// <param name="Orientation">The TIFF orientation code, from 1 to 8.</param>
/// <param name="Raw">The stored raw sample layout.</param>
/// <param name="PreviewSize">The dimensions of the largest primary preview, if present.</param>
/// <param name="ColorFilterPatternSize">The repeat dimensions of a color filter array, or zero for linear raw.</param>
/// <param name="ColorFilterPattern">The plane indices in one repeat, listed row by row.</param>
/// <param name="ColorFilterPlaneColors">The TIFF-EP color codes in plane index order.</param>
[DebuggerDisplay("{UniqueCameraModel,nq}: DNG {Version}")]
public sealed record DngMetadata(
    Version Version,
    Version BackwardVersion,
    string UniqueCameraModel,
    int Orientation,
    DngRawLayout Raw,
    ImageSize? PreviewSize,
    ImageSize ColorFilterPatternSize,
    ReadOnlyMemory<byte> ColorFilterPattern,
    ReadOnlyMemory<byte> ColorFilterPlaneColors);
