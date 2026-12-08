// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One picture of a test clip.</summary>
/// <param name="Options">The header fields and model updates.</param>
/// <param name="Macroblocks">The macroblocks in raster order.</param>
internal sealed record Vp6TestPictureStep(Vp6TestPictureOptions Options, Vp6TestMacroblock[] Macroblocks);
