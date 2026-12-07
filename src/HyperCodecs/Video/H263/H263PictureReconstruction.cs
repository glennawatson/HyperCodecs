// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The picture surfaces, coding mode and intra prediction state used during reconstruction.</summary>
/// <param name="Header">The picture geometry and coding modes.</param>
/// <param name="Destination">The picture being reconstructed.</param>
/// <param name="Reference">The fully reconstructed preceding picture, or null for an intra picture.</param>
/// <param name="History">The reusable Annex I coefficient predictors.</param>
internal readonly record struct H263PictureReconstruction(H263PictureHeader Header, VideoFrame Destination, VideoFrame? Reference, H263IntraHistory? History);
