// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The coding modes signalled in an H.263 picture header.</summary>
/// <param name="Motion">The vector coding and interpolation rules.</param>
/// <param name="Warp">The optional reference warp.</param>
/// <param name="UsesModifiedQuantization">Whether the picture uses Annex T quantizers and levels.</param>
internal readonly record struct H263PictureCoding(H263PictureMotion Motion, H263WarpSignal Warp, bool UsesModifiedQuantization)
{
    /// <summary>Gets whether the header signals Annex I coefficient prediction.</summary>
    internal bool UsesAdvancedIntra { get; init; }

    /// <summary>Gets whether the header signals Annex S alternative inter codes.</summary>
    internal bool UsesAlternativeInterCodes { get; init; }

    /// <summary>Gets whether to search separately for the four luma motion vectors.</summary>
    internal bool UsesBlockVectors { get; init; }

    /// <summary>Gets the Annex K slice layout.</summary>
    internal H263SliceOptions Slices { get; init; }

    /// <summary>Gets the frame identifier to write in the subsequent slice headers.</summary>
    internal uint SliceFrameIdentifier { get; init; }

    /// <summary>Gets the Annex K slice submodes signalled by the picture.</summary>
    internal H263SliceMode SliceMode => Slices.Mode;
}
