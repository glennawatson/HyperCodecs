// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Emf;

/// <summary>Indicates the space a graphics handle occupies in the device context.</summary>
internal enum EmfObjectKind
{
    /// <summary>An unused handle table slot.</summary>
    Empty = 0,

    /// <summary>A pen used for strokes.</summary>
    Pen = 1,

    /// <summary>A brush used for fills.</summary>
    Brush = 2,
}
