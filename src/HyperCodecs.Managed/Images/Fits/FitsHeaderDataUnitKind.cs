// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The primary or extension declaration of a FITS header data unit.</summary>
internal enum FitsHeaderDataUnitKind
{
    /// <summary>An extension with a layout not interpreted as an image.</summary>
    Other = 0,

    /// <summary>The primary array.</summary>
    Primary = 1,

    /// <summary>An uncompressed image extension.</summary>
    Image = 2,

    /// <summary>A binary table that may carry compressed pixels.</summary>
    Table = 3,
}
