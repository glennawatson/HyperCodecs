// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The WebP animation's canvas and global composition data.</summary>
/// <param name="Canvas">The logical screen dimensions.</param>
/// <param name="Start">The first chunk offset after ANIM.</param>
/// <param name="Background">The native word storing the RGBA background bytes.</param>
internal readonly record struct WebpAnimationInformation(ImageSize Canvas, int Start, uint Background);
