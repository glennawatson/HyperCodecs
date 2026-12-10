// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>
/// The pixels that fall in one cell of the colour histogram. Counting a pixel touches only its own bin, so the count and the sums
/// share one 32-byte record, two to a cache line, rather than four separate arrays that would each need a line. The sums are 64-bit
/// so no image size can overflow them; 16-byte bins with 32-bit sums measured no faster on 1080p frames.
/// </summary>
/// <param name="Count">The pixels.</param>
/// <param name="Red">The sum of their red values.</param>
/// <param name="Green">The sum of their green values.</param>
/// <param name="Blue">The sum of their blue values.</param>
[DebuggerDisplay("PaletteBin Count {Count}, Red {Red}, Green {Green}, Blue {Blue}")]
internal readonly record struct PaletteBin(int Count, long Red, long Green, long Blue);
