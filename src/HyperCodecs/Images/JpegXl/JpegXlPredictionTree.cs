// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reads and evaluates a Modular meta-adaptive prediction tree.</summary>
internal static class JpegXlPredictionTree
{
    /// <summary>The size of the bounded tree storage for one image group.</summary>
    internal const int MaximumNodes = 255;

    /// <summary>The number of context identifiers for describing the tree.</summary>
    private const int TreeContexts = 6;

    /// <summary>The context for the split threshold.</summary>
    private const int ThresholdContext = 0;

    /// <summary>The context for selecting the split property.</summary>
    private const int PropertyContext = 1;

    /// <summary>The context for selecting the predictor.</summary>
    private const int PredictorContext = 2;

    /// <summary>The context for the prediction offset.</summary>
    private const int OffsetContext = 3;

    /// <summary>The context for the residual multiplier exponent.</summary>
    private const int MultiplierLogContext = 4;

    /// <summary>The context for the residual multiplier bits.</summary>
    private const int MultiplierBitsContext = 5;

    /// <summary>Reads the Modular tree in ISO/IEC 18181-1:2024 Annex H breadth-first order.</summary>
    /// <param name="bits">The codestream reader.</param>
    /// <param name="nodes">The destination for the decision nodes and leaves.</param>
    /// <param name="cancellationToken">Cancels tree parsing.</param>
    /// <returns>The tree size, context count and weighted prediction requirement.</returns>
    /// <exception cref="InvalidDataException">A decision property is outside the standard range.</exception>
    internal static JpegXlTreeLayout Read(ref JpegXlBits bits, scoped Span<JpegXlDecision> nodes, CancellationToken cancellationToken)
    {
        const int MaximumProperty = 256;
        var entropy = JpegXlEntropy.Read(ref bits, TreeContexts, allowRuns: false);
        entropy.Start(ref bits);
        var pending = 1;
        var nextContext = 0;
        var nextNode = 0;
        var weighted = false;
        while (nextNode < pending)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = nextNode;
            nextNode++;
            var property = entropy.ReadValue(ref bits, PropertyContext);
            if (property == 0)
            {
                var leaf = ReadLeaf(ref bits, entropy, nextContext);
                nodes[index] = new(0, 0, 0, leaf);
                weighted |= leaf.Predictor == JpegXlPredictor.Weighted;
                nextContext++;
                continue;
            }

            if (property > MaximumProperty)
            {
                throw new InvalidDataException("Invalid JPEG XL prediction tree property.");
            }

            var propertyIndex = (JpegXlProperty)(property - 1);
            var threshold = JpegXlHybridInteger.Signed(entropy.ReadValue(ref bits, ThresholdContext));
            nodes[index] = new(pending, propertyIndex, threshold, default);
            weighted |= propertyIndex == JpegXlProperty.WeightedError;
            pending += sizeof(ushort);
            JpegXlHeader.RequireSupported(pending <= nodes.Length, "large prediction trees");
        }

        if (!entropy.AtEnd)
        {
            throw new InvalidDataException("Invalid final JPEG XL prediction tree entropy state.");
        }

        return new(pending, nextContext, weighted);
    }

    /// <summary>Follows the sample's properties to its prediction leaf.</summary>
    /// <param name="nodes">The prediction tree.</param>
    /// <param name="sample">The properties required for the current sample.</param>
    /// <param name="previousChannels">The descriptors of the preceding channels.</param>
    /// <param name="samples">The sample values of the channels decoded so far.</param>
    /// <returns>The leaf's prediction parameters.</returns>
    internal static JpegXlPrediction Resolve(
        ReadOnlySpan<JpegXlDecision> nodes,
        in JpegXlSample sample,
        ReadOnlySpan<JpegXlChannel> previousChannels,
        ReadOnlySpan<int> samples)
    {
        var current = nodes[0];
        while (current.Child != 0)
        {
            var value = JpegXlProperties.Read(current.Property, in sample, previousChannels, samples);
            current = nodes[current.Child + (value > current.Threshold ? 0 : 1)];
        }

        return current.Leaf;
    }

    /// <summary>Reads the integer prediction parameters for a leaf.</summary>
    /// <param name="bits">The codestream reader.</param>
    /// <param name="entropy">The tree's entropy decoder.</param>
    /// <param name="context">The residual context of the leaf.</param>
    /// <returns>The prediction parameters.</returns>
    /// <exception cref="InvalidDataException">The multiplier fields do not form a valid multiplier.</exception>
    private static JpegXlPrediction ReadLeaf(ref JpegXlBits bits, JpegXlEntropy entropy, int context)
    {
        var predictor = (JpegXlPredictor)entropy.ReadValue(ref bits, PredictorContext);
        if ((uint)predictor > (uint)JpegXlPredictor.AverageSurround)
        {
            throw new InvalidDataException("Invalid JPEG XL Modular predictor.");
        }

        var offset = JpegXlHybridInteger.Signed(entropy.ReadValue(ref bits, OffsetContext));
        var log = entropy.ReadValue(ref bits, MultiplierLogContext);
        var multiplier = entropy.ReadValue(ref bits, MultiplierBitsContext);
        const int MaximumLog = 31;
        if (log >= MaximumLog || multiplier >= (1U << (MaximumLog - (int)log)) - 1)
        {
            throw new InvalidDataException("Invalid JPEG XL Modular multiplier.");
        }

        return new(context, predictor, offset, (multiplier + 1) << (int)log);
    }
}
