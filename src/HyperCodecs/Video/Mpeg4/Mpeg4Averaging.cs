// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>How a prediction is combined with what is already in the picture and how its half samples round.</summary>
internal enum Mpeg4Averaging
{
    /// <summary>The prediction replaces the picture samples, and half samples round up.</summary>
    Put = 0,

    /// <summary>The prediction replaces the picture samples, and half samples round down (the rounding control bit of the picture is set).</summary>
    PutRoundingDown = 1,

    /// <summary>The prediction is averaged with the picture samples, which hold the forward prediction of a bidirectional macroblock.</summary>
    Average = 2,
}
