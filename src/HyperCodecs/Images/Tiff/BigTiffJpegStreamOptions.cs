// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Tiff;

/// <summary>The JPEG encoding and strip or tile settings.</summary>
/// <param name="Quality">The JPEG quantisation quality.</param>
/// <param name="Sampling">The JPEG color and chroma spacing.</param>
/// <param name="TileSize">The stored tile dimensions, or null for strips.</param>
internal readonly record struct BigTiffJpegStreamOptions(int Quality, JpegEncoderSampling Sampling, ImageSize? TileSize);
