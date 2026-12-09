// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Icc;

/// <summary>Describes a linearization curve and the resulting XYZ matrix column.</summary>
/// <param name="Colorant">The nonnegative relative XYZ values at full linear channel intensity.</param>
/// <param name="Curve">
/// No entries for an identity curve, one for a nonzero unsigned 8.8 gamma, or two or more for equally spaced
/// samples scaled from zero to 65535. The memory must not change while the encoder reads it.
/// </param>
[DebuggerDisplay("{Colorant}, {Curve.Length} curve entries")]
public readonly record struct IccRedGreenBlueDisplayChannel(IccXyz Colorant, ReadOnlyMemory<ushort> Curve);
