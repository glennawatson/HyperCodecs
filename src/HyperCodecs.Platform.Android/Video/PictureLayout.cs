// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Describes the visible region of a padded Android picture.</summary>
/// <param name="Format">Android colour format.</param>
/// <param name="Stride">Luma bytes per row.</param>
/// <param name="Rows">Allocated luma rows.</param>
/// <param name="Left">First visible column.</param>
/// <param name="Top">First visible row.</param>
internal readonly record struct PictureLayout(int Format, int Stride, int Rows, int Left, int Top)
{
    /// <summary>Checks the visible rectangle before computing byte offsets.</summary>
    /// <param name="frame">Destination picture.</param>
    /// <returns>Whether the decoder can supply the entire picture.</returns>
    internal bool Fits(VideoFrame frame) =>
        Format is CopyMediaPicture.Planar or CopyMediaPicture.Interleaved
        && Left >= 0 && Top >= 0
        && Stride >= (long)Left + frame.Width && Rows >= (long)Top + frame.Height;
}
