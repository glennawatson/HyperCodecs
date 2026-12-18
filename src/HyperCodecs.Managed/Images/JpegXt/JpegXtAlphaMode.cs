// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXt;

/// <summary>The alpha composition method specified in the AMUL box.</summary>
internal enum JpegXtAlphaMode
{
    /// <summary>Interprets the foreground as entirely opaque.</summary>
    Opaque = 0,

    /// <summary>Leaves the straight colour samples unchanged.</summary>
    Straight = 1,

    /// <summary>Divides the premultiplied samples by alpha.</summary>
    Premultiplied = 2,

    /// <summary>Removes the matte colour before dividing by alpha.</summary>
    MatteRemoval = 3,
}
