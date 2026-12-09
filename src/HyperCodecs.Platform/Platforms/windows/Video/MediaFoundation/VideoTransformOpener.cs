// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Platform.Video.MediaFoundation;

/// <summary>Opens a transform that decodes a coding at a picture size.</summary>
/// <param name="subtype">The coding, <c>MFVideoFormat_H264</c> or <c>MFVideoFormat_HEVC</c>.</param>
/// <param name="width">The width of the pictures in pixels.</param>
/// <param name="height">The height of the pictures in pixels.</param>
/// <param name="failure">Receives why no transform was made, when none was.</param>
/// <returns>The transform, or <see langword="null"/>.</returns>
internal delegate VideoTransform? VideoTransformOpener(Guid subtype, int width, int height, out DecoderFailure failure);
