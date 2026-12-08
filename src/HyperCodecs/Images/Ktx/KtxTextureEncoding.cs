// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Selects the storage of an sRGB KTX texture.</summary>
public enum KtxTextureEncoding
{
    /// <summary>Stores straight RGBA8 samples without compression.</summary>
    RedGreenBlueAlpha8 = 0,

    /// <summary>Stores BC7 sRGB blocks using mode 6's shared RGBA indices.</summary>
    Bc7 = 1,
}
