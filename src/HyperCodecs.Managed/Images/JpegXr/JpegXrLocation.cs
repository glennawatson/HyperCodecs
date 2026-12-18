// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>The stored dimensions, display orientation, and byte ranges of the first image.</summary>
/// <param name="Size">The dimensions in the directory before display orientation.</param>
/// <param name="Orientation">The directory's preferred display transform.</param>
/// <param name="ImageOffset">The byte offset of the primary codestream, or zero for a raw codestream.</param>
/// <param name="ImageLength">The length of the primary codestream in bytes.</param>
/// <param name="AlphaLength">The length of a separate alpha codestream, or zero if absent.</param>
/// <param name="PixelFormat">The directory's channel layout and numeric sample representation.</param>
internal readonly record struct JpegXrLocation(
    ImageSize Size,
    JpegXrOrientation Orientation,
    int ImageOffset,
    int ImageLength,
    int AlphaLength,
    Guid PixelFormat);
