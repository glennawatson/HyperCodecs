// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Flac;

/// <summary>The selected representation of a fixed-block FLAC frame.</summary>
/// <param name="Size">The samples per channel in this frame.</param>
/// <param name="Assignment">The FLAC independent or stereo channel assignment.</param>
/// <param name="Number">The zero-based frame number.</param>
internal readonly record struct FlacFrameLayout(int Size, int Assignment, uint Number);
