// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The contributions of one source component to the packed destination.</summary>
/// <param name="Precision">The codestream source range.</param>
/// <param name="Direct">A mask with a single low bit in each directly mapped output byte.</param>
/// <param name="Indexed">Whether the lookup table contributes any output bytes.</param>
internal readonly record struct Jp2PaletteRoute(Jpeg2000SamplePrecision Precision, uint Direct, bool Indexed);
