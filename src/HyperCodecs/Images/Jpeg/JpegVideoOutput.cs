// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Places a JPEG picture or field in the destination video planes.</summary>
/// <param name="Frame">The picture being reconstructed, or null for still-image plane output.</param>
/// <param name="FirstRow">The first output row, zero for a complete picture or top field.</param>
/// <param name="RowStep">The distance between the completed rows in the video planes.</param>
internal readonly record struct JpegVideoOutput(VideoFrame? Frame, int FirstRow, int RowStep);
