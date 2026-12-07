// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The stored geometry and channel layout of a JPEG XL image.</summary>
/// <param name="Size">The image dimensions.</param>
/// <param name="Gray">Whether the image has one colour channel.</param>
/// <param name="Alpha">Whether the image has a straight alpha channel.</param>
internal readonly record struct JpegXlMetadata(ImageSize Size, bool Gray, bool Alpha);
