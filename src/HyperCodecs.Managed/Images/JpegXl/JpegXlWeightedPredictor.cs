// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Tracks the JPEG XL Modular weighted predictor's two rows of adaptive errors.</summary>
internal ref struct JpegXlWeightedPredictor
{
    /// <summary>The number of component predictors.</summary>
    internal const int Predictors = 4;

    /// <summary>The number of bits of fractional prediction precision.</summary>
    private const int Precision = 3;

    /// <summary>The rounding offset at fractional prediction precision.</summary>
    private const int Rounding = (1 << (Precision - 1)) - 1;

    /// <summary>The denominator shift for error coefficients.</summary>
    private const int CoefficientScale = 5;

    /// <summary>The minimum weight added to each prediction.</summary>
    private const int MinimumWeight = 4;

    /// <summary>The fixed-point shift for reciprocal weights.</summary>
    private const int ReciprocalShift = 24;

    /// <summary>The shift subtracted from the sum's logarithm during weight normalisation.</summary>
    private const int WeightScale = 4;

    /// <summary>The number of fields in each sample's error history.</summary>
    private const int ErrorFields = Predictors + 1;

    /// <summary>The scaled prediction and component errors for two rows.</summary>
    private readonly Span<int> _errors;

    /// <summary>The currently computed component predictions.</summary>
    private readonly Span<int> _predictions;

    /// <summary>The coefficient and predictor weights.</summary>
    private readonly ReadOnlySpan<byte> _parameters;

    /// <summary>The width of the reconstructed plane.</summary>
    private readonly int _width;

    /// <summary>The previous combined prediction before removing fractional bits.</summary>
    private int _combined;

    /// <summary>Initializes a new instance of the <see cref="JpegXlWeightedPredictor"/> struct.</summary>
    /// <param name="errors">The reused error storage for two rows.</param>
    /// <param name="predictions">The scratch space for four component predictions.</param>
    /// <param name="parameters">The coefficient and predictor weights.</param>
    /// <param name="width">The plane width.</param>
    internal JpegXlWeightedPredictor(Span<int> errors, Span<int> predictions, ReadOnlySpan<byte> parameters, int width)
    {
        _errors = errors;
        _predictions = predictions;
        _parameters = parameters;
        _width = width;
        _errors.Clear();
    }

    /// <summary>Finds the error history length for a channel width.</summary>
    /// <param name="width">The number of samples in a row.</param>
    /// <returns>The number of integers needed for the error history.</returns>
    internal static int ErrorLength(int width) => (width + sizeof(ushort)) * sizeof(ushort) * ErrorFields;

    /// <summary>Computes the weighted prediction and neighbouring error from ISO/IEC 18181-1:2024 Annex H.</summary>
    /// <param name="neighbours">The reconstructed neighbouring samples.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="y">The sample row.</param>
    /// <returns>The predicted sample and its decision property.</returns>
    internal JpegXlWeightedValue Predict(JpegXlNeighbours neighbours, int x, int y)
    {
        if (_errors.IsEmpty)
        {
            return default;
        }

        var position = Position(x, y);
        var westError = x == 0 ? 0 : _errors[position.Current - ErrorFields];
        var northError = _errors[position.North];
        var northwestError = _errors[position.Northwest];
        var northeastError = _errors[position.Northeast];
        var worst = Worse(Worse(westError, northError), northwestError);
        worst = Worse(worst, northeastError);
        var surrounding = new JpegXlWeightedErrors(westError, northError, northwestError, northeastError);
        ComputeGuesses(neighbours, surrounding);
        _combined = Combine(position);
        if (((northError ^ westError) | (northError ^ northwestError)) <= 0)
        {
            var minimum = Math.Min(neighbours.Left, Math.Min(neighbours.TopRight, neighbours.Top)) << Precision;
            var maximum = Math.Max(neighbours.Left, Math.Max(neighbours.TopRight, neighbours.Top)) << Precision;
            _combined = Math.Clamp(_combined, minimum, maximum);
        }

        return new((_combined + Rounding) >> Precision, worst);
    }

    /// <summary>Updates the predictor error using the actual reconstructed sample.</summary>
    /// <param name="sample">The decoded channel value.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="y">The sample row.</param>
    internal void Update(int sample, int x, int y)
    {
        if (_errors.IsEmpty)
        {
            return;
        }

        var position = Position(x, y);
        var value = sample << Precision;
        _errors[position.Current] = _combined - value;
        for (var index = 0; index < Predictors; index++)
        {
            var field = index + 1;
            var error = (Math.Abs(_predictions[index] - value) + Rounding) >> Precision;
            _errors[position.Current + field] = error;
            _errors[position.North + ErrorFields + field] += error;
        }
    }

    /// <summary>Returns the signed error with the larger magnitude.</summary>
    /// <param name="first">The first error.</param>
    /// <param name="second">The other error.</param>
    /// <returns>The larger error, retaining its sign.</returns>
    private static int Worse(int first, int second) => Math.Abs(second) > Math.Abs(first) ? second : first;

    /// <summary>Computes the locations of the nearby error records.</summary>
    /// <param name="x">The sample column.</param>
    /// <param name="y">The sample row.</param>
    /// <returns>The offsets into the two-row error history.</returns>
    private readonly JpegXlErrorPosition Position(int x, int y)
    {
        var stride = (_width + sizeof(ushort)) * ErrorFields;
        var previous = (y & 1) == 0 ? 0 : stride;
        var column = x * ErrorFields;
        var north = previous + column;
        var northeast = x < _width - 1 ? north + ErrorFields : north;
        return new(stride - previous + column, north, northeast, x != 0 ? north - ErrorFields : north);
    }

    /// <summary>Applies the four error-corrected prediction formulas.</summary>
    /// <param name="neighbours">The reconstructed neighbouring samples.</param>
    /// <param name="errors">The signed errors of the surrounding predictions.</param>
    private void ComputeGuesses(JpegXlNeighbours neighbours, JpegXlWeightedErrors errors)
    {
        const int Third = 2;
        const int Fourth = 3;
        const int Fifth = 4;
        const int Sixth = 5;
        const int Seventh = 6;
        var north = neighbours.Top << Precision;
        var west = neighbours.Left << Precision;
        var northeast = neighbours.TopRight << Precision;
        var northwest = neighbours.TopLeft << Precision;
        var northNorth = neighbours.TopTop << Precision;
        var westNorthError = errors.West + errors.North;
        _predictions[0] = west + northeast - north;
        _predictions[1] = north - (((westNorthError + errors.Northeast) * _parameters[0]) >> CoefficientScale);
        _predictions[Third] = west - (((westNorthError + errors.Northwest) * _parameters[1]) >> CoefficientScale);
        var adjustment = (errors.Northwest * _parameters[Third]) + (errors.North * _parameters[Fourth])
            + (errors.Northeast * _parameters[Fifth]) + ((northNorth - north) * _parameters[Sixth])
            + ((northwest - west) * _parameters[Seventh]);
        _predictions[Fourth] = north - (adjustment >> CoefficientScale);
    }

    /// <summary>Combines the component predictions using their nearby errors.</summary>
    /// <param name="position">The neighbouring error positions.</param>
    /// <returns>The weighted prediction at the internal fractional precision.</returns>
    private int Combine(JpegXlErrorPosition position)
    {
        const int FirstWeight = 7;
        Span<int> weights = stackalloc int[Predictors];
        var sum = 0;
        for (var index = 0; index < Predictors; index++)
        {
            var field = index + 1;
            var error = _errors[position.North + field] + _errors[position.Northeast + field] + _errors[position.Northwest + field];
            var shift = Math.Max(0, BitOperations.Log2((uint)error + 1) - CoefficientScale);
            var reciprocal = (1 << ReciprocalShift) / ((error >> shift) + 1);
            var weight = MinimumWeight + ((_parameters[FirstWeight + index] * reciprocal) >> shift);
            weights[index] = weight;
            sum += weight;
        }

        return WeightedAverage(weights, sum);
    }

    /// <summary>Normalises weights and evaluates the fixed-point average.</summary>
    /// <param name="weights">The component weights.</param>
    /// <param name="sum">The total weight before normalisation.</param>
    /// <returns>The averaged component prediction.</returns>
    private readonly int WeightedAverage(scoped ReadOnlySpan<int> weights, int sum)
    {
        var shift = BitOperations.Log2((uint)sum) - WeightScale;
        long prediction = 0;
        var normalized = 0;
        for (var index = 0; index < Predictors; index++)
        {
            var weight = weights[index] >> shift;
            normalized += weight;
            prediction += (long)_predictions[index] * weight;
        }

        prediction += (normalized >> 1) - 1;
        return (int)((prediction * ((1 << ReciprocalShift) / normalized)) >> ReciprocalShift);
    }

    /// <summary>The offsets into the two-row error history.</summary>
    /// <param name="Current">The current record offset.</param>
    /// <param name="North">The record immediately above.</param>
    /// <param name="Northeast">The record above and to the right.</param>
    /// <param name="Northwest">The record above and to the left.</param>
    private readonly record struct JpegXlErrorPosition(int Current, int North, int Northeast, int Northwest);

    /// <summary>The signed surrounding prediction errors.</summary>
    /// <param name="West">The error to the left.</param>
    /// <param name="North">The error above.</param>
    /// <param name="Northwest">The error above and to the left.</param>
    /// <param name="Northeast">The error above and to the right.</param>
    private readonly record struct JpegXlWeightedErrors(int West, int North, int Northwest, int Northeast);
}
