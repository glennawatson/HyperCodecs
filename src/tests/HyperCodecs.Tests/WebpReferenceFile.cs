// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A WebP file and its reference frames.</summary>
/// <param name="Width">The canvas width.</param>
/// <param name="Height">The canvas height.</param>
/// <param name="Lossy">Whether the file holds lossy colour, which libwebp upsamples differently, so only the alpha plane is compared.</param>
/// <param name="Base64">The file bytes as base64, which may span several lines.</param>
/// <param name="FrameHashes">The SHA-256 of each coalesced RGBA frame, or of its alpha plane when lossy, as upper-case hexadecimal.</param>
internal sealed record WebpReferenceFile(int Width, int Height, bool Lossy, string Base64, string[] FrameHashes)
{
    /// <summary>Gets the file bytes.</summary>
    internal byte[] Bytes => Convert.FromBase64String(Base64);
}
