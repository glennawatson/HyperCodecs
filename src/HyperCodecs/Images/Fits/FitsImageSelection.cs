// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Selects one plane from a FITS header and data unit (HDU).</summary>
/// <param name="HduIndex">The zero-based HDU index, with zero for the primary HDU.</param>
/// <param name="PlaneIndex">The zero-based plane index, with the third FITS axis varying fastest.</param>
[DebuggerDisplay("HDU {HduIndex}, plane {PlaneIndex}")]
public readonly record struct FitsImageSelection(int HduIndex, int PlaneIndex);
