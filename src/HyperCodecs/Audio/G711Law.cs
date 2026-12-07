// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Audio;

/// <summary>The companding law used for G.711 code words.</summary>
public enum G711Law
{
    /// <summary>The A-law curve.</summary>
    ALaw = 0,

    /// <summary>The mu-law curve.</summary>
    MuLaw = 1,
}
