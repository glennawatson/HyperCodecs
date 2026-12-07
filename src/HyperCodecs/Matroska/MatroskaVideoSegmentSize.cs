// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Matroska;

/// <summary>The measured Segment size and fixed-duration timestamp fields.</summary>
/// <param name="PayloadLength">The known byte length of the complete Segment payload.</param>
/// <param name="Duration">The Segment duration in milliseconds, or zero when unspecified.</param>
/// <param name="FrameNanoseconds">The default frame duration in nanoseconds, or zero when unspecified.</param>
internal readonly record struct MatroskaVideoSegmentSize(ulong PayloadLength, double Duration, ulong FrameNanoseconds);
