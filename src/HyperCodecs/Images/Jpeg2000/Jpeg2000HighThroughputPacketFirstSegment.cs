// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies a nonempty first cleanup, after any initial placeholder passes.</summary>
/// <param name="Pass">The zero-based index of the cleanup pass.</param>
/// <param name="Length">The cleanup segment bytes, or zero for a placeholder-only packet.</param>
internal readonly record struct Jpeg2000HighThroughputPacketFirstSegment(int Pass, int Length);
