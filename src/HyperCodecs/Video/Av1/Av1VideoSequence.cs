// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Video.Av1;

/// <summary>Decoding fields shared by the pictures of a monochrome AV1 sequence.</summary>
/// <param name="Size">The maximum coded picture dimensions.</param>
/// <param name="WidthBits">Bits used by a frame size override for width.</param>
/// <param name="HeightBits">Bits used by a frame size override for height.</param>
/// <param name="Superblock">The largest partition dimension.</param>
/// <param name="OrderBits">Bits used by order hints, or zero when disabled.</param>
/// <param name="ScreenTools">Zero or one for a fixed screen-tool flag, or two when chosen per frame.</param>
/// <param name="IntegerMotion">Zero or one for fixed integer motion, or two when chosen per frame.</param>
/// <param name="Tools">Sequence flags that affect decoding.</param>
/// <param name="Reduced">True for a reduced still-picture header.</param>
/// <param name="Still">True for a still-picture sequence.</param>
/// <param name="FullRange">Whether the coded samples use the full byte range.</param>
internal readonly record struct Av1VideoSequence(
    ImageSize Size,
    int WidthBits,
    int HeightBits,
    int Superblock,
    int OrderBits,
    int ScreenTools,
    int IntegerMotion,
    Av1VideoTools Tools,
    bool Reduced,
    bool Still,
    bool FullRange);
