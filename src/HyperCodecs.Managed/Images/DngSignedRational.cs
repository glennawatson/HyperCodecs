// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>A signed fraction as stored in a TIFF SRATIONAL field.</summary>
/// <param name="Numerator">The signed numerator.</param>
/// <param name="Denominator">The positive denominator.</param>
[DebuggerDisplay("{Numerator}/{Denominator}")]
public readonly record struct DngSignedRational(int Numerator, int Denominator);
