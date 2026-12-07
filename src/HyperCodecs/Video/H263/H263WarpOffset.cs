// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>A pair of Annex P warping parameters measured in half luma pixels.</summary>
/// <param name="Horizontal">The horizontal component.</param>
/// <param name="Vertical">The vertical component.</param>
[System.Diagnostics.DebuggerDisplay("({Horizontal}, {Vertical})")]
public readonly record struct H263WarpOffset(int Horizontal, int Vertical);
