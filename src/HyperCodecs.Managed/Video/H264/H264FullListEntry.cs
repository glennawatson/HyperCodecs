// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The picture a reference list modification command puts into a list.</summary>
/// <param name="Frame">The frame.</param>
/// <param name="Structure">The structure of the picture inside the frame.</param>
/// <param name="LongTerm">Whether the picture is a long-term reference.</param>
/// <param name="Number">The picture number, or the long-term picture number.</param>
internal readonly record struct H264FullListEntry(H264FullFrame Frame, H264FullStructure Structure, bool LongTerm, int Number);
