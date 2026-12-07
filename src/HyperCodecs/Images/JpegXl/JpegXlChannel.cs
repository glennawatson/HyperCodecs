// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Locates a decoded Modular channel or palette table.</summary>
/// <param name="Size">The channel dimensions.</param>
/// <param name="Offset">The channel's offset in the sample storage.</param>
/// <param name="Meta">Whether the channel is a palette table.</param>
internal readonly record struct JpegXlChannel(ImageSize Size, int Offset, bool Meta)
{
    /// <summary>Gets the number of samples in the channel.</summary>
    internal int Length => Size.Width * Size.Height;
}
