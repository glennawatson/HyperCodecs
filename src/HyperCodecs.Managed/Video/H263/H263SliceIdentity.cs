// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The signalled picture fields that can change the slice frame identifier within a sequence.</summary>
/// <param name="Format">The format and sample aspect ratio.</param>
/// <param name="Motion">The vector mode and interpolation rounding.</param>
/// <param name="Warp">The explicit reference warp, if present.</param>
/// <param name="IsPredictive">Whether the picture is predicted from a reference.</param>
internal readonly record struct H263SliceIdentity(H263SourceFormat Format, H263PictureMotion Motion, H263WarpSignal Warp, bool IsPredictive);
