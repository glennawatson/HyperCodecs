// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The explicit weight and offset a test writes for one reference picture.</summary>
/// <param name="LumaWeight">The luma weight, or 1 shifted by the denominator when the reference has no luma weight.</param>
/// <param name="LumaOffset">The luma offset.</param>
/// <param name="ChromaWeight">The chroma weight.</param>
/// <param name="ChromaOffset">The chroma offset.</param>
/// <param name="HasLuma">Whether the luma weight and offset are written.</param>
/// <param name="HasChroma">Whether the chroma weights and offsets are written.</param>
internal readonly record struct H264TestWeight(int LumaWeight, int LumaOffset, int ChromaWeight, int ChromaOffset, bool HasLuma, bool HasChroma);
