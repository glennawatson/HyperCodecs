// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes the independently framed Zstandard strips of a TIFF page.</summary>
internal static class TiffZstandardRaster
{
    /// <summary>Encodes each strip and records its length before directory emission.</summary>
    /// <param name="pixels">The complete packed TIFF sample data.</param>
    /// <param name="stripBytes">The decoded size of a complete strip.</param>
    /// <param name="alignment">The file alignment of strip starts in bytes.</param>
    /// <param name="lengths">Receives the exact encoded byte count of each strip.</param>
    /// <param name="output">Receives the staged strip data.</param>
    /// <param name="cancellationToken">Cancels compression.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, int stripBytes, int alignment, Span<int> lengths, scoped ref TiffStripBuffer output, CancellationToken cancellationToken)
    {
        var remaining = pixels;
        ZstandardEncoderWorkspace workspace = default;
        try
        {
            for (var strip = 0; strip < lengths.Length; strip++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.Pad(TiffDeflateRaster.Padding(output.Length, alignment));
                var count = Math.Min(stripBytes, remaining.Length);
                lengths[strip] = WriteStrip(remaining[..count], ref output, ref workspace, cancellationToken);
                remaining = remaining[count..];
            }
        }
        finally
        {
            workspace.Release();
        }
    }

    /// <summary>Appends one complete Zstandard frame to the staged strip data.</summary>
    /// <param name="samples">The packed samples in the strip.</param>
    /// <param name="output">The staged strip data.</param>
    /// <param name="workspace">The match storage reused across strips.</param>
    /// <param name="cancellationToken">Cancels compression.</param>
    /// <returns>The encoded strip length, excluding any alignment padding.</returns>
    internal static int WriteStrip(
        ReadOnlySpan<byte> samples,
        scoped ref TiffStripBuffer output,
        scoped ref ZstandardEncoderWorkspace workspace,
        CancellationToken cancellationToken)
    {
        var destination = output.GetSpan(ZstandardFrameEncoder.MaximumEncodedLength(samples.Length));
        var written = ZstandardFrameEncoder.Encode(samples, destination, ref workspace, cancellationToken);
        output.Advance(written);
        return written;
    }
}
