// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Psd;

/// <summary>How the layer section classifies the first extra composite plane.</summary>
internal enum PsdLayerTransparency
{
    /// <summary>No layer information declares whether the plane is alpha.</summary>
    Unspecified = 0,

    /// <summary>The plane is a saved channel, not merged transparency.</summary>
    Opaque = 1,

    /// <summary>The plane contains merged transparency over a white matte.</summary>
    Merged = 2,
}
