// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.MpegVideo;

/// <summary>The header information shared by the macroblocks of one picture.</summary>
/// <param name="Sequence">The coded sequence geometry.</param>
/// <param name="Header">The active type and motion range codes.</param>
/// <param name="Picture">The active picture parameters.</param>
/// <param name="References">The available anchors for motion compensation.</param>
internal readonly record struct MpegVideoSlicePlan(MpegVideoSequence Sequence, MpegVideoPictureHeader Header, MpegVideoPictureCoding Picture, MpegVideoReferences References)
{
    /// <summary>Gets the macroblock rows covered by one coded picture.</summary>
    internal int Rows => Picture.IsField ? Sequence.Rows >> 1 : Sequence.Rows;
}
