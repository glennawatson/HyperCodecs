// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.IffIlbm;

/// <summary>The interpretation of the values assembled from the color planes.</summary>
internal enum IlbmColorMode
{
    /// <summary>Palette indices or grayscale when no palette is supplied.</summary>
    Indexed = 0,

    /// <summary>The sixth plane halves the intensity of the palette colors.</summary>
    ExtraHalfBright = 1,

    /// <summary>The top two bits select a palette entry or change one component of the previous pixel.</summary>
    HoldAndModify = 2,

    /// <summary>Eight consecutive planes per component in red, green, blue order.</summary>
    RedGreenBlue = 3,
}
