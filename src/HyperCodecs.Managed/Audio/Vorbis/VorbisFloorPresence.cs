// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Vorbis;

/// <summary>The packet decoder's result for a channel's floor.</summary>
internal enum VorbisFloorPresence
{
    /// <summary>The channel synthesizes zero.</summary>
    Absent = 0,

    /// <summary>The channel has its own floor curve.</summary>
    Present = 1,

    /// <summary>The packet contains an invalid floor code.</summary>
    Invalid = 2,
}
