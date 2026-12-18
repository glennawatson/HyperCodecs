// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>How a macroblock's prediction is divided.</summary>
internal enum Mpeg4PredictionType
{
    /// <summary>One vector predicts the whole macroblock.</summary>
    Frame = 0,

    /// <summary>A vector predicts each luminance block.</summary>
    FourVectors = 1,

    /// <summary>A vector predicts each field of the macroblock.</summary>
    Field = 2,

    /// <summary>Global motion predicts the whole macroblock.</summary>
    GlobalMotion = 3,
}
