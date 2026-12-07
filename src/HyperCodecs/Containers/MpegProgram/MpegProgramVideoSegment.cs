// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>The location of one video payload inside a program stream.</summary>
/// <param name="FileOffset">The payload's physical byte offset in the file.</param>
/// <param name="VideoOffset">The corresponding offset in the joined elementary video stream.</param>
/// <param name="Length">The number of video bytes in the payload.</param>
/// <param name="PresentationTimestamp">The clock for the first picture starting in the payload, if supplied.</param>
internal readonly record struct MpegProgramVideoSegment(long FileOffset, long VideoOffset, int Length, long? PresentationTimestamp)
{
    /// <summary>Gets the first video offset after this payload.</summary>
    internal long VideoEnd => VideoOffset + Length;
}
