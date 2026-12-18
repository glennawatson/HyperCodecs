// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Controls lossy floating-point FITS tile quantization.</summary>
/// <param name="Step">The positive distance between quantized values in the original sample units.</param>
/// <param name="DitherSeed">Zero for no dithering, or a seed from 1 through 10,000 for subtractive dithering.</param>
/// <param name="PreserveZero">Whether dithered zero samples must remain exactly zero.</param>
[DebuggerDisplay("Step {Step}, seed {DitherSeed}, preserve zero: {PreserveZero}")]
public readonly record struct FitsQuantizedEncodingOptions(double Step, int DitherSeed, bool PreserveZero);
