// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>The weights and offsets a slice gives one reference picture.</summary>
/// <param name="LumaWeight">The luma weight.</param>
/// <param name="LumaOffset">The luma offset.</param>
/// <param name="BlueWeight">The Cb weight.</param>
/// <param name="BlueOffset">The Cb offset.</param>
/// <param name="RedWeight">The Cr weight.</param>
/// <param name="RedOffset">The Cr offset.</param>
/// <param name="HasLuma">Whether the slice sent luma weights; otherwise the default weight applies.</param>
/// <param name="HasChroma">Whether the slice sent chroma weights; otherwise the default weight applies.</param>
[DebuggerDisplay("H264Weight: {LumaWeight}, {LumaOffset}")]
public readonly record struct H264Weight(int LumaWeight, int LumaOffset, int BlueWeight, int BlueOffset, int RedWeight, int RedOffset, bool HasLuma, bool HasChroma);
