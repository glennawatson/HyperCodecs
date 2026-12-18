// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dng;

/// <summary>The location and dimensions of a selected preview.</summary>
/// <param name="Offset">The byte offset of its directory.</param>
/// <param name="Size">The stored dimensions.</param>
internal readonly record struct DngPreviewLocation(ulong Offset, ImageSize Size)
{
    /// <summary>Gets the preview size in pixels for comparing candidates.</summary>
    internal long Area => (long)Size.Width * Size.Height;
}
