// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>Distinguishes usable objects from unoccupied slots in the WMF object table.</summary>
internal enum WmfObjectKind
{
    /// <summary>An available object table slot.</summary>
    Empty = 0,

    /// <summary>A pen used for a shape outline or stroke.</summary>
    Pen = 1,

    /// <summary>A brush used to fill a shape.</summary>
    Brush = 2,
}
