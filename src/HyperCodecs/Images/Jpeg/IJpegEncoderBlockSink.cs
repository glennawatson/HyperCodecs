// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Consumes quantised blocks in interleaved frame order.</summary>
internal interface IJpegEncoderBlockSink : IJpegRestartSink
{
    /// <summary>Consumes one block.</summary>
    /// <param name="coefficients">The block in natural coefficient order.</param>
    /// <param name="pair">The component's table pair.</param>
    /// <param name="predictor">The current average predictor for the component.</param>
    void WriteBlock(scoped ReadOnlySpan<int> coefficients, int pair, scoped ref int predictor);
}
