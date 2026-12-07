// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Positions a JPEG 2000 component's sample centres relative to its SIZ sampling lattice (T.800 A.9.1).</summary>
/// <param name="Horizontal">The horizontal offset in units of 1/65536 of the component's sample spacing.</param>
/// <param name="Vertical">The vertical offset in units of 1/65536 of the component's sample spacing.</param>
[DebuggerDisplay("({Horizontal}, {Vertical}) / 65536")]
public readonly record struct Jpeg2000ComponentRegistration(ushort Horizontal, ushort Vertical);
