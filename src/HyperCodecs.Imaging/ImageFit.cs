// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>How content is sized into a box.</summary>
public enum ImageFit
{
    /// <summary>Fills the box exactly, changing the content's shape if the proportions differ.</summary>
    Stretch = 0,

    /// <summary>Keeps the proportions and fits all of the content inside the box, leaving bars of background.</summary>
    Contain = 1,

    /// <summary>Keeps the proportions and fills the whole box, cutting off the content that falls outside it.</summary>
    Cover = 2,
}
