// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names the deterministic byte patterns used to build Zstandard test data.</summary>
public enum ZstandardSampleKind
{
    /// <summary>Words picked at random from a short vocabulary.</summary>
    Text = 0,

    /// <summary>Fixed-size records with a counter and a few random fields.</summary>
    Records = 1,

    /// <summary>Alternating stretches of text and noise.</summary>
    Mixed = 2,

    /// <summary>Random bytes that cannot be compressed.</summary>
    Noise = 3,

    /// <summary>Only zero bytes.</summary>
    Zero = 4,

    /// <summary>Words in a repeating order with rare changes.</summary>
    Pattern = 5,
}
