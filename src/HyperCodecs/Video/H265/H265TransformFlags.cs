// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The coded block flags of a transform unit.</summary>
/// <param name="Luma">Whether the luma block has coefficients.</param>
/// <param name="Chroma">The flags of the chroma blocks that belong to the unit; for 4x4 luma units of subsampled video these are the parent's flags.</param>
internal readonly record struct H265TransformFlags(bool Luma, H265ChromaCodedBlockFlag Chroma);
