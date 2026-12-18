// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs;

/// <summary>Holds the arithmetic state of one slice decoder.</summary>
/// <param name="Value">The offset followed by the buffered bits.</param>
/// <param name="Range">The width of the current interval.</param>
/// <param name="Extra">The buffered bits after the offset.</param>
/// <param name="Loaded">The bit position of the next byte to load.</param>
internal readonly record struct CabacRegisters(ulong Value, int Range, int Extra, long Loaded);
