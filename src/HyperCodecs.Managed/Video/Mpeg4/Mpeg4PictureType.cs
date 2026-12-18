// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The coding type of a video object plane (ISO/IEC 14496-2 Table 6-20).</summary>
internal enum Mpeg4PictureType
{
    /// <summary>An intra picture that needs no reference.</summary>
    Intra = 0,

    /// <summary>A predicted picture that references the previous anchor.</summary>
    Predictive = 1,

    /// <summary>A bidirectional picture that references the previous and the next anchor.</summary>
    Bidirectional = 2,

    /// <summary>A sprite picture, which uses global motion compensation when the layer enables it.</summary>
    Sprite = 3,
}
