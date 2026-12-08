// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The coding-independent code points of a JPH parameterized colour specification (T.814 D.4.3 and ITU-T H.273).</summary>
/// <param name="ColorPrimaries">The H.273 ColourPrimaries value.</param>
/// <param name="TransferCharacteristics">The H.273 TransferCharacteristics value.</param>
/// <param name="MatrixCoefficients">The H.273 MatrixCoefficients value.</param>
/// <param name="FullRange">The H.273 VideoFullRangeFlag.</param>
[DebuggerDisplay("Primaries {ColorPrimaries}, transfer {TransferCharacteristics}, matrix {MatrixCoefficients}, full range {FullRange}")]
public readonly record struct Jpeg2000ParameterizedColor(ushort ColorPrimaries, ushort TransferCharacteristics, ushort MatrixCoefficients, bool FullRange);
