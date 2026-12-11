// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Creates and encodes the structured sample planes used by the H.263 workloads.</summary>
internal static class H263BenchmarkPictures
{
    /// <summary>Fills a plane with repeated columns, vertical gradients and optional alternating displacement.</summary>
    /// <param name="samples">The plane to fill.</param>
    /// <param name="stride">The number of samples in a row.</param>
    /// <param name="phase">The displacement, in samples, reversed every eight rows.</param>
    internal static void FillPlane(Span<byte> samples, int stride, int phase)
    {
        const int BlockShift = 3;
        const int RowVariation = 7;
        const int ColumnVariation = 13;
        const int StripeWidth = 17;
        for (var row = 0; row < samples.Length / stride; row++)
        {
            var shift = ((row >> BlockShift) & 1) == 0 ? phase : -phase;
            for (var column = 0; column < stride; column++)
            {
                samples[(row * stride) + column] = unchecked((byte)((row * RowVariation) + (((column + shift) % StripeWidth) * ColumnVariation)));
            }
        }
    }

    /// <summary>Reuses the encoded buffer for the next picture.</summary>
    /// <param name="encoder">The warmed encoder.</param>
    /// <param name="picture">The source picture.</param>
    /// <param name="intra">Whether the picture is independent of any reference.</param>
    /// <param name="output">The reusable packet buffer.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The byte count of the new picture.</returns>
    internal static int Encode(H263Encoder encoder, VideoFrame picture, bool intra, ArrayBufferWriter<byte> output, CancellationToken cancellationToken)
    {
        output.ResetWrittenCount();
        _ = encoder.Encode(picture, intra, output, cancellationToken);
        return output.WrittenCount;
    }
}
