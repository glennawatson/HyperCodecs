// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>The row operation a fill reduces to once the blend mode and the colour's alpha are known.</summary>
internal enum FillMode
{
    /// <summary>The fill changes no pixel.</summary>
    Nothing = 0,

    /// <summary>Every pixel becomes the colour.</summary>
    Replace = 1,

    /// <summary>The colour is drawn over each pixel, which shows through its transparency.</summary>
    Over = 2,

    /// <summary>The colour is added to each pixel, stopping at 255.</summary>
    Add = 3,
}
