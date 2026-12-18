// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Gif;

/// <summary>The defined GIF89a Graphic Control Extension disposal methods.</summary>
public enum GifDisposal
{
    /// <summary>No disposal is specified.</summary>
    Unspecified = 0,

    /// <summary>Leaves the displayed image in place.</summary>
    Keep = 1,

    /// <summary>Restores the image rectangle to the logical screen background.</summary>
    RestoreBackground = 2,

    /// <summary>Restores the pixels that the image replaced.</summary>
    RestorePrevious = 3,
}
