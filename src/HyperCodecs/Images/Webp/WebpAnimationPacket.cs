// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>The compressed image and operations for one WebP display frame.</summary>
/// <param name="Layout">The frame rectangle and coded image.</param>
/// <param name="Start">The chunk offset used to replay the frame.</param>
/// <param name="Milliseconds">The encoded frame delay.</param>
/// <param name="Dispose">Whether the rectangle returns to the background after display.</param>
internal readonly record struct WebpAnimationPacket(WebpFrameLayout Layout, int Start, int Milliseconds, bool Dispose);
