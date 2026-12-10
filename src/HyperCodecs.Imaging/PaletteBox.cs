// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A box of histogram cells, the inclusive cell range on each axis, and the pixels inside it.</summary>
/// <param name="Low">The lowest cell on each axis.</param>
/// <param name="High">The highest cell on each axis.</param>
/// <param name="Count">The pixels inside.</param>
[DebuggerDisplay("PaletteBox Low {Low}, High {High}, Count {Count}")]
internal readonly record struct PaletteBox(PaletteCell Low, PaletteCell High, long Count);
