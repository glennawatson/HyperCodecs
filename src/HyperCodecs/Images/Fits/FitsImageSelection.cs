// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Selects one plane from a FITS header data unit.</summary>
/// <param name="HeaderDataUnitIndex">The zero-based header data unit index, with zero for the primary header data unit.</param>
/// <param name="PlaneIndex">The zero-based plane index, with the third FITS axis varying fastest.</param>
[DebuggerDisplay("Header data unit {HeaderDataUnitIndex}, plane {PlaneIndex}")]
public readonly record struct FitsImageSelection(int HeaderDataUnitIndex, int PlaneIndex);
