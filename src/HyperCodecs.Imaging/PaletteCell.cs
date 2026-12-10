// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A cell position in the colour histogram.</summary>
/// <param name="Red">The red cell.</param>
/// <param name="Green">The green cell.</param>
/// <param name="Blue">The blue cell.</param>
[DebuggerDisplay("PaletteCell Red {Red}, Green {Green}, Blue {Blue}")]
internal readonly record struct PaletteCell(int Red, int Green, int Blue);
