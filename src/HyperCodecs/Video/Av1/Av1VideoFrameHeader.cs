// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Avif;

namespace HyperCodecs.Video.Av1;

/// <summary>Decoded fields for one complete AV1 frame or show-existing instruction.</summary>
/// <param name="Picture">Presentation and independence flags.</param>
/// <param name="Tile">Quantizer, transform and adaptation flags for tile decoding.</param>
/// <param name="Inter">Reference and motion fields for an inter frame.</param>
/// <param name="Existing">The slot to present, or negative one to decode a new picture.</param>
/// <param name="Refresh">Mask of refreshed reference slots.</param>
/// <param name="Invalidate">Mask of slots whose signalled hints invalidate them.</param>
/// <param name="OrderHint">The coded frame order hint.</param>
/// <param name="DefaultCumulativeDistributionFunction">Whether reference slots retain the default non-coefficient CDFs.</param>
internal readonly record struct Av1VideoFrameHeader(
    Av1FramePicture Picture,
    Av1StillFrame Tile,
    Av1InterFrame Inter,
    int Existing,
    int Refresh,
    int Invalidate,
    int OrderHint,
    bool DefaultCumulativeDistributionFunction);
