// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Decodes a single lossless Modular group as specified in Annex H.</summary>
internal static class JpegXlModular
{
    /// <summary>Reconstructs and packs the image's sample planes.</summary>
    /// <param name="group">The encoded group.</param>
    /// <param name="metadata">The image geometry and channel layout.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="cancellationToken">Cancels group decoding.</param>
    /// <exception cref="InvalidDataException">The group contains excess coded data.</exception>
    internal static void Decode(ReadOnlySpan<byte> group, JpegXlMetadata metadata, Span<byte> destination, CancellationToken cancellationToken)
    {
        var bits = new JpegXlBits(group);
        JpegXlHeader.RequireSupported(bits.Flag() && bits.Flag(), "non-default global Modular data");
        var channelCount = (metadata.Gray ? 1 : JpegXlPixels.RedGreenBlueChannels) + (metadata.Alpha ? 1 : 0);
        Span<JpegXlDecision> nodes = stackalloc JpegXlDecision[JpegXlPredictionTree.MaximumNodes];
        var layout = JpegXlPredictionTree.Read(ref bits, nodes, cancellationToken);
        var entropy = JpegXlEntropy.Read(ref bits, layout.Contexts, allowRuns: true);
        JpegXlHeader.RequireSupported(bits.Flag(), "a local Modular prediction tree");
        Span<byte> weightParameters = stackalloc byte[JpegXlWeightParameters.Length];
        JpegXlWeightParameters.Read(ref bits, weightParameters);
        Span<JpegXlChannel> channels = stackalloc JpegXlChannel[JpegXlTransforms.MaximumChannels];
        Span<JpegXlTransform> transforms = stackalloc JpegXlTransform[JpegXlTransforms.MaximumTransforms];
        var transformed = JpegXlTransforms.Read(ref bits, metadata.Size, channelCount, channels, transforms, cancellationToken);
        entropy.Start(ref bits);
        var errorLength = layout.Weighted ? JpegXlWeightedPredictor.ErrorLength(transformed.MaximumWidth) : 0;
        var samples = ArrayPool<int>.Shared.Rent(transformed.TotalSamples + errorLength);
        try
        {
            var workspace = samples.AsSpan(0, transformed.TotalSamples + errorLength);
            for (var channel = 0; channel < transformed.Channels; channel++)
            {
                if (channels[channel].Length == 0)
                {
                    continue;
                }

                JpegXlPixels.ReadPlane(
                    ref bits,
                    entropy,
                    nodes[..layout.Nodes],
                    new(channel, transformed.TotalSamples, channels[..transformed.Channels], weightParameters),
                    workspace,
                    cancellationToken);
            }

            bits.Align();
            if (bits.Remaining != 0 || !entropy.AtEnd)
            {
                throw new InvalidDataException("The JPEG XL Modular group contains excess coded samples.");
            }

            JpegXlTransforms.Reverse(transforms[..transformed.Transforms], channels, workspace, transformed, cancellationToken);
            JpegXlPixels.Pack(workspace, channels[..channelCount], destination, metadata, cancellationToken);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(samples);
        }
    }
}
