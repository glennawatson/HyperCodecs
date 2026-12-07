// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Sequence-level parameters supported by the single-superblock monochrome decoder.</summary>
/// <param name="Size">The coded frame dimensions.</param>
/// <param name="FullRange">True for luma samples covering the full byte range.</param>
internal readonly record struct Av1StillSequence(ImageSize Size, bool FullRange);
