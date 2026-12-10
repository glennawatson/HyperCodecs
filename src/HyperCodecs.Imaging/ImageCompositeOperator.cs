// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>Which parts of a layer and the pixels beneath it are kept, as the Porter-Duff operators of W3C Compositing Level 1 section 9 define.</summary>
public enum ImageCompositeOperator
{
    /// <summary>Neither is kept.</summary>
    Clear = 0,

    /// <summary>Only the layer is kept.</summary>
    Copy = 1,

    /// <summary>The layer over the pixels beneath.</summary>
    SourceOver = 2,

    /// <summary>The pixels beneath over the layer.</summary>
    DestinationOver = 3,

    /// <summary>The layer where the pixels beneath are opaque.</summary>
    SourceIn = 4,

    /// <summary>The pixels beneath where the layer is opaque.</summary>
    DestinationIn = 5,

    /// <summary>The layer where the pixels beneath are transparent.</summary>
    SourceOut = 6,

    /// <summary>The pixels beneath where the layer is transparent.</summary>
    DestinationOut = 7,

    /// <summary>The layer over the pixels beneath, only where they are opaque.</summary>
    SourceAtop = 8,

    /// <summary>The pixels beneath over the layer, only where it is opaque.</summary>
    DestinationAtop = 9,

    /// <summary>Each where the other is transparent.</summary>
    Xor = 10,

    /// <summary>Both added together.</summary>
    Lighter = 11,
}
