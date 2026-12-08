// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Opus;

/// <summary>The scratch arrays the inverse transform of a CELT frame works in.</summary>
internal sealed class CeltSynthesisWorkspace
{
    /// <summary>Gets the block being built: a frame of samples and the overlap after it.</summary>
    internal float[] Block { get; } = new float[CeltDecoder.MaximumFrameSize + CeltDecoder.Overlap];

    /// <summary>Gets the scratch space of the transform.</summary>
    internal float[] Transform { get; } = new float[CeltModifiedDiscreteCosineTransform.ScratchSize];
}
