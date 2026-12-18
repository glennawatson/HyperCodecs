// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegLs;

/// <summary>Encodes modulo-256 prediction residuals and adapts their contexts.</summary>
internal static class JpegLsWritePrediction
{
    /// <summary>Writes a regular residual with the bias correction from T.87 A.4 and A.5.</summary>
    /// <param name="entropy">The current scan writer.</param>
    /// <param name="contexts">The shared regular and run contexts.</param>
    /// <param name="previous">The preceding row with virtual edge samples.</param>
    /// <param name="current">The input row with its virtual left sample.</param>
    /// <param name="column">The padded column of the sample.</param>
    /// <param name="index">The signed context identifier.</param>
    /// <param name="parameters">The eight-bit lossless coding parameters.</param>
    internal static void WriteRegular(
        scoped ref JpegLsEntropyWriter entropy,
        scoped Span<JpegLsContext> contexts,
        scoped ReadOnlySpan<ushort> previous,
        scoped ReadOnlySpan<ushort> current,
        int column,
        int index,
        in JpegLsParameters parameters)
    {
        ref var context = ref contexts[Math.Abs(index)];
        var sign = index < 0 ? -1 : 1;
        var estimate = JpegLsPrediction.Predictor(current[column - 1], previous[column], previous[column - 1]);
        var prediction = JpegLsPrediction.CorrectPrediction(estimate, sign, context.Correction, parameters.MaximumValue);

        // Converting to a signed byte wraps the residual into the interval [-128, 127].
        var error = unchecked((sbyte)((current[column] - prediction) * sign));
        var order = JpegLsPrediction.GetGolombOrder(context.Magnitude, context.Count);
        var mappedError = JpegLsPrediction.UsesSpecialMapping(context, order) ? ~error : error;
        var mapped = mappedError >= 0 ? mappedError + mappedError : -(mappedError + mappedError) - 1;
        entropy.WriteMappedResidual(mapped, order, parameters.Limit, parameters.ResidualBits);
        context = JpegLsPrediction.UpdateRegular(context, error, parameters);
    }

    /// <summary>Writes the residual that ends a run, using the context selected by T.87 A.7.2.</summary>
    /// <param name="entropy">The current scan writer.</param>
    /// <param name="contexts">The shared regular and run contexts.</param>
    /// <param name="neighbors">The run value and sample immediately above the interruption.</param>
    /// <param name="sample">The input component at the interruption position.</param>
    /// <param name="type">The run interruption context index.</param>
    /// <param name="limit">The reduced Golomb code limit for this run index.</param>
    /// <param name="parameters">The eight-bit lossless coding parameters.</param>
    internal static void WriteInterruption(
        scoped ref JpegLsEntropyWriter entropy,
        scoped Span<JpegLsContext> contexts,
        JpegLsNeighbors neighbors,
        ushort sample,
        int type,
        int limit,
        in JpegLsParameters parameters)
    {
        var error = unchecked((sbyte)Difference(neighbors, sample, type));
        ref var context = ref contexts[JpegLsPrediction.RegularContexts + type];
        var order = JpegLsPrediction.GetRunGolombOrder(context, type);
        var reverse = JpegLsPrediction.ReversesRunMapping(context, order);
        var magnitude = Math.Abs((int)error);
        var map = error != 0 && (error > 0) == reverse ? 1 : 0;
        var mapped = magnitude + magnitude - type - map;
        entropy.WriteMappedResidual(mapped, order, limit, parameters.ResidualBits);
        context = JpegLsPrediction.UpdateRun(context, mapped, type, error, parameters.Thresholds.Reset);
    }

    /// <summary>Orients the run interruption difference toward the selected neighbour.</summary>
    /// <param name="neighbors">The adjacent prediction samples.</param>
    /// <param name="sample">The interruption sample.</param>
    /// <param name="type">The run interruption context index.</param>
    /// <returns>The signed prediction difference.</returns>
    private static int Difference(JpegLsNeighbors neighbors, ushort sample, int type)
    {
        if (type != 0)
        {
            return sample - neighbors.Left;
        }

        var above = neighbors.Above;
        return neighbors.Left > above ? above - sample : sample - above;
    }
}
