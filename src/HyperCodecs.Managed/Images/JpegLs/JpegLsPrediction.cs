// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.JpegLs;

/// <summary>Reconstructs JPEG-LS samples using the current context and causal neighbours.</summary>
internal static class JpegLsPrediction
{
    /// <summary>The number of regular contexts after sign normalization.</summary>
    internal const int RegularContexts = 365;

    /// <summary>The combined regular and run interruption context count.</summary>
    internal const int ContextCount = RegularContexts + RunContexts;

    /// <summary>The number of adaptive run interruption contexts.</summary>
    private const int RunContexts = 2;

    /// <summary>The number of signed gradient buckets.</summary>
    private const int QuantizedLevels = 9;

    /// <summary>The first gradient's contextual weight.</summary>
    private const int FirstWeight = QuantizedLevels * QuantizedLevels;

    /// <summary>The highest signed gradient bucket magnitude.</summary>
    private const int FarGradient = 4;

    /// <summary>The next highest signed gradient bucket magnitude.</summary>
    private const int LargeGradient = 3;

    /// <summary>The intermediate signed gradient bucket magnitude.</summary>
    private const int MediumGradient = 2;

    /// <summary>The minimum prediction bias correction.</summary>
    private const int MinimumCorrection = -128;

    /// <summary>The maximum prediction bias correction.</summary>
    private const int MaximumCorrection = 127;

    /// <summary>The initial residual magnitude offset defined by T.87 A.2.</summary>
    private const int InitialMagnitudeOffset = 32;

    /// <summary>The divisor for the initial residual magnitude estimate.</summary>
    private const int InitialMagnitudeDivisor = 64;

    /// <summary>The lower bound of the initial residual magnitude estimate.</summary>
    private const int MinimumInitialMagnitude = 2;

    /// <summary>Resets the statistics for an independently coded segment.</summary>
    /// <param name="contexts">The regular and run interruption contexts.</param>
    /// <param name="range">The number of different quantized residuals.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Initialize(Span<JpegLsContext> contexts, int range) =>
        contexts.Fill(new(Math.Max(MinimumInitialMagnitude, (range + InitialMagnitudeOffset) / InitialMagnitudeDivisor), 1, 0, 0, 0));

    /// <summary>Finds the signed context ID from three already reconstructed gradients.</summary>
    /// <param name="previous">The preceding row including its edge samples.</param>
    /// <param name="current">The current row including its left edge sample.</param>
    /// <param name="index">The column offset within the row.</param>
    /// <param name="parameters">The scan's coding parameters.</param>
    /// <returns>The signed context ID, or zero for a flat neighbourhood.</returns>
    internal static int GetContext(ReadOnlySpan<ushort> previous, ReadOnlySpan<ushort> current, int index, in JpegLsParameters parameters)
    {
        var above = previous[index];
        var corner = previous[index - 1];
        return (Quantize(previous[index + 1] - above, parameters) * FirstWeight)
             + (Quantize(above - corner, parameters) * QuantizedLevels)
             + Quantize(corner - current[index - 1], parameters);
    }

    /// <summary>Decodes a regular sample and updates its adaptive context.</summary>
    /// <param name="entropy">The coded scan reader.</param>
    /// <param name="context">The normalized coding context.</param>
    /// <param name="sign">The sign used during context normalization.</param>
    /// <param name="prediction">The uncorrected median edge prediction.</param>
    /// <param name="parameters">The scan coding parameters.</param>
    /// <returns>The reconstructed sample.</returns>
    internal static ushort ReadRegular(
        scoped ref JpegLsEntropy entropy,
        scoped ref JpegLsContext context,
        int sign,
        int prediction,
        in JpegLsParameters parameters)
    {
        var predicted = CorrectPrediction(prediction, sign, context.Correction, parameters.MaximumValue);
        var golombOrder = GetGolombOrder(context.Magnitude, context.Count);
        var mapped = entropy.ReadMappedResidual(golombOrder, parameters.Limit, parameters.ResidualBits);
        var error = (mapped >> 1) ^ -(mapped & 1);
        if (parameters.Near == 0 && UsesSpecialMapping(context, golombOrder))
        {
            error = ~error;
        }

        ValidateError(error, parameters.Range);
        context = UpdateRegular(context, error, parameters);
        return Reconstruct(predicted, sign * error, parameters);
    }

    /// <summary>Decodes an interruption and updates its independent run context.</summary>
    /// <param name="entropy">The coded scan reader.</param>
    /// <param name="contexts">The adaptive coding contexts.</param>
    /// <param name="neighbors">The adjacent lossless or reconstructed sample values.</param>
    /// <param name="type">The run interruption context selector.</param>
    /// <param name="limit">The limited Golomb code length at the current run index.</param>
    /// <param name="parameters">The scan coding parameters.</param>
    /// <returns>The reconstructed sample.</returns>
    internal static ushort ReadRunInterruption(
        scoped ref JpegLsEntropy entropy,
        scoped Span<JpegLsContext> contexts,
        JpegLsNeighbors neighbors,
        int type,
        int limit,
        in JpegLsParameters parameters)
    {
        ref var context = ref contexts[RegularContexts + type];
        var golombOrder = GetRunGolombOrder(context, type);
        var mapped = entropy.ReadMappedResidual(golombOrder, limit, parameters.ResidualBits);
        var value = mapped + type;
        var lowBit = value & 1;
        var magnitude = (value + lowBit) >> 1;
        var negative = (lowBit != 0) != ReversesRunMapping(context, golombOrder);
        var error = negative ? -magnitude : magnitude;
        ValidateError(error, parameters.Range);
        context = UpdateRun(context, mapped, type, error, parameters.Thresholds.Reset);
        if (type != 0)
        {
            return Reconstruct(neighbors.Left, error, parameters);
        }

        return Reconstruct(neighbors.Above, neighbors.Left > neighbors.Above ? -error : error, parameters);
    }

    /// <summary>Returns the median edge prediction for the causal neighbours.</summary>
    /// <param name="left">The current row's left neighbour.</param>
    /// <param name="above">The previous row's neighbour at the column.</param>
    /// <param name="corner">The previous row's left neighbour.</param>
    /// <returns>The uncorrected prediction.</returns>
    internal static int Predictor(int left, int above, int corner)
    {
        var maximum = Math.Max(left, above);
        var minimum = Math.Min(left, above);
        return left + above - Math.Clamp(corner, minimum, maximum);
    }

    /// <summary>Applies the signed context correction within the sample range.</summary>
    /// <param name="prediction">The uncorrected prediction.</param>
    /// <param name="sign">The sign used to normalize the context.</param>
    /// <param name="correction">The current prediction correction.</param>
    /// <param name="maximum">The largest permitted sample.</param>
    /// <returns>The corrected prediction.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CorrectPrediction(int prediction, int sign, int correction, int maximum) =>
        Math.Clamp(prediction + (sign * correction), 0, maximum);

    /// <summary>Checks whether the lossless regular mapping reverses the residual sign.</summary>
    /// <param name="context">The residual history.</param>
    /// <param name="order">The Golomb remainder width.</param>
    /// <returns>Whether the bias is negative enough to use the alternative mapping.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool UsesSpecialMapping(JpegLsContext context, int order) =>
        order == 0 && context.Bias + context.Bias <= -context.Count;

    /// <summary>Checks whether positive run residuals use the odd code instead of negative ones.</summary>
    /// <param name="context">The run interruption statistics.</param>
    /// <param name="order">The Golomb remainder width.</param>
    /// <returns>Whether the run mapping order is reversed.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool ReversesRunMapping(JpegLsContext context, int order) =>
        order == 0 && context.Negative + context.Negative < context.Count;

    /// <summary>Finds the Golomb remainder width for a run interruption context.</summary>
    /// <param name="context">The run interruption statistics.</param>
    /// <param name="type">The run interruption context index.</param>
    /// <returns>The remainder width.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetRunGolombOrder(JpegLsContext context, int type) =>
        GetGolombOrder(context.Magnitude + ((context.Count >> 1) * type), context.Count);

    /// <summary>Finds the smallest Golomb order that encodes the average residual.</summary>
    /// <param name="magnitude">The summed absolute residuals.</param>
    /// <param name="count">The scaled number of observations.</param>
    /// <returns>The remainder width.</returns>
    internal static int GetGolombOrder(int magnitude, int count)
    {
        var golombOrder = 0;
        while (((long)count << golombOrder) < magnitude)
        {
            golombOrder++;
        }

        return golombOrder;
    }

    /// <summary>Adapts regular residual statistics and the context's prediction correction.</summary>
    /// <param name="context">The current context statistics.</param>
    /// <param name="error">The signed residual.</param>
    /// <param name="parameters">The residual scale and reset threshold.</param>
    /// <returns>The updated context.</returns>
    internal static JpegLsContext UpdateRegular(JpegLsContext context, int error, in JpegLsParameters parameters)
    {
        var rescale = context.Count == parameters.Thresholds.Reset ? 1 : 0;
        var count = (context.Count >> rescale) + 1;
        var magnitude = (context.Magnitude + Math.Abs(error)) >> rescale;
        var bias = (context.Bias + (error * parameters.Step)) >> rescale;
        var correction = context.Correction;
        if (bias <= -count)
        {
            bias = Math.Max(bias + count, 1 - count);
            correction = Math.Max(correction - 1, MinimumCorrection);
        }
        else if (bias > 0)
        {
            bias = Math.Min(bias - count, 0);
            correction = Math.Min(correction + 1, MaximumCorrection);
        }

        return new(magnitude, count, bias, correction, 0);
    }

    /// <summary>Adapts the magnitude and negative sign counts for run interruptions.</summary>
    /// <param name="context">The current context statistics.</param>
    /// <param name="mapped">The mapped residual.</param>
    /// <param name="type">The run interruption context selector.</param>
    /// <param name="error">The signed residual.</param>
    /// <param name="reset">The context count limit.</param>
    /// <returns>The updated run interruption context.</returns>
    internal static JpegLsContext UpdateRun(JpegLsContext context, int mapped, int type, int error, int reset)
    {
        var rescale = context.Count == reset ? 1 : 0;
        return new(
            (context.Magnitude + ((mapped + 1 - type) >> 1)) >> rescale,
            (context.Count >> rescale) + 1,
            0,
            0,
            (context.Negative + (error < 0 ? 1 : 0)) >> rescale);
    }

    /// <summary>Checks a residual after inverting the adaptive error mapping.</summary>
    /// <param name="error">The signed residual.</param>
    /// <param name="range">The number of possible residual values.</param>
    /// <exception cref="InvalidDataException">The residual is outside the permitted signed range.</exception>
    private static void ValidateError(int error, int range)
    {
        if (error < -(range >> 1) || error >= ((range + 1) >> 1))
        {
            throw new InvalidDataException("A JPEG-LS residual is outside RANGE.");
        }
    }

    /// <summary>Quantizes a gradient into one of the nine T.87 A.3 context buckets.</summary>
    /// <param name="gradient">The signed gradient between two reconstructed samples.</param>
    /// <param name="parameters">The gradient thresholds.</param>
    /// <returns>The signed bucket.</returns>
    private static int Quantize(int gradient, in JpegLsParameters parameters)
    {
        var magnitude = Math.Abs(gradient);
        if (magnitude <= parameters.Near)
        {
            return 0;
        }

        var thresholds = parameters.Thresholds;
        var bucket = magnitude switch
        {
            _ when magnitude >= thresholds.Third => FarGradient,
            _ when magnitude >= thresholds.Second => LargeGradient,
            _ when magnitude >= thresholds.First => MediumGradient,
            _ => 1,
        };
        return gradient < 0 ? -bucket : bucket;
    }

    /// <summary>Inverts modulo reduction and near-lossless residual quantization.</summary>
    /// <param name="prediction">The corrected prediction.</param>
    /// <param name="error">The signed residual oriented to the prediction.</param>
    /// <param name="parameters">The sample maximum, range and reconstruction bound.</param>
    /// <returns>The clipped sample.</returns>
    private static ushort Reconstruct(int prediction, int error, in JpegLsParameters parameters)
    {
        var sample = prediction + (error * parameters.Step);
        if (sample < -parameters.Near)
        {
            sample += parameters.Range * parameters.Step;
        }
        else if (sample > parameters.MaximumValue + parameters.Near)
        {
            sample -= parameters.Range * parameters.Step;
        }

        return (ushort)Math.Clamp(sample, 0, parameters.MaximumValue);
    }
}
