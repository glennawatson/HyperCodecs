// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>Writes the model update sections of a test picture.</summary>
internal static class Vp6TestModelUpdates
{
    /// <summary>The probability that a predefined mode statistics set follows.</summary>
    internal const int PredefinedModeProbability = 174;

    /// <summary>The probability that mode statistic changes follow.</summary>
    internal const int ModeChangesProbability = 254;

    /// <summary>The probability that one mode statistic changes.</summary>
    internal const int ModeChangeProbability = 205;

    /// <summary>The mode statistics per context.</summary>
    internal const int StatisticsPerContext = Vp6Tables.ModeCount * Vp6Model.StatisticsPerMode;

    /// <summary>The bits of a predefined mode statistics set number.</summary>
    private const int PredefinedModeBits = 4;

    /// <summary>The predefined set chosen.</summary>
    private const int PredefinedSet = 11;

    /// <summary>A mode statistic change coded by the tree.</summary>
    private const int TreeChange = 8;

    /// <summary>The bits of a literal mode statistic change.</summary>
    private const int LiteralChangeBits = 7;

    /// <summary>A literal mode statistic change, before scaling by four.</summary>
    private const int LiteralChange = 90;

    /// <summary>The bits of a coefficient band.</summary>
    private const int BandBits = 4;

    /// <summary>The number of coefficient bands a position may take.</summary>
    private const int Bands = 16;

    /// <summary>The step between the probabilities written by the update writers, chosen to visit many values.</summary>
    private const int ProbabilityStep = 37;

    /// <summary>The largest probability an update can code.</summary>
    private const int LargestProbability = 254;

    /// <summary>Writes a predefined set and two changes, one tree coded and one literal, for the first context only.</summary>
    /// <param name="stream">The stream.</param>
    internal static void PredefinedAndChangedModes(Vp6TestBoolStream stream)
    {
        stream.Bool(true, PredefinedModeProbability);
        stream.Literal(PredefinedSet, PredefinedModeBits);
        stream.Bool(true, ModeChangesProbability);
        stream.Bool(true, ModeChangeProbability);
        stream.Flag(false);
        stream.Tree(Vp6Tables.ModeStatisticChangeTree, Vp6Tables.ModeStatisticChangeProbabilities, TreeChange);
        stream.Bool(true, ModeChangeProbability);
        stream.Flag(true);
        stream.Tree(Vp6Tables.ModeStatisticChangeTree, Vp6Tables.ModeStatisticChangeProbabilities, 0);
        stream.Literal(LiteralChange, LiteralChangeBits);
        for (var index = Vp6Model.StatisticsPerMode; index < StatisticsPerContext; index++)
        {
            stream.Bool(false, ModeChangeProbability);
        }

        for (var context = 1; context < Vp6Tables.ModeContextCount; context++)
        {
            stream.Bool(false, PredefinedModeProbability);
            stream.Bool(false, ModeChangesProbability);
        }
    }

    /// <summary>Writes no mode statistic updates.</summary>
    /// <param name="stream">The stream.</param>
    internal static void NoModes(Vp6TestBoolStream stream)
    {
        for (var context = 0; context < Vp6Tables.ModeContextCount; context++)
        {
            stream.Bool(false, PredefinedModeProbability);
            stream.Bool(false, ModeChangesProbability);
        }
    }

    /// <summary>Writes an update for every vector probability.</summary>
    /// <param name="stream">The stream.</param>
    internal static void AllVectors(Vp6TestBoolStream stream)
    {
        var value = 0;
        foreach (var probability in Vp6Tables.VectorShortAndSignUpdateProbabilities)
        {
            stream.Bool(true, probability);
            value = WriteNextProbability(stream, value);
        }

        value = Changed(stream, Vp6Tables.ShortVectorTreeUpdateProbabilities, value);
        _ = Changed(stream, Vp6Tables.LongVectorBitUpdateProbabilities, value);
    }

    /// <summary>Writes an update for every coefficient probability and a band for every position.</summary>
    /// <param name="stream">The stream.</param>
    internal static void AllCoefficients(Vp6TestBoolStream stream)
    {
        var value = Changed(stream, Vp6Tables.FirstCoefficientUpdateProbabilities, 0);
        stream.Flag(true);
        var updates = Vp6Tables.CoefficientBandUpdateProbabilities;
        for (var position = 1; position < Vp6Tables.BlockSize; position++)
        {
            stream.Bool(true, updates[position]);
            stream.Literal((position * ProbabilityStep) % Bands, BandBits);
        }

        value = Changed(stream, Vp6Tables.ZeroRunUpdateProbabilities, value);
        _ = Changed(stream, Vp6Tables.LaterCoefficientUpdateProbabilities, value);
    }

    /// <summary>Writes updates for every other coefficient probability, so a key picture's running defaults carry over the gaps.</summary>
    /// <param name="stream">The stream.</param>
    internal static void AlternateCoefficients(Vp6TestBoolStream stream)
    {
        var value = Alternate(stream, Vp6Tables.FirstCoefficientUpdateProbabilities, 0);
        stream.Flag(false);
        value = Alternate(stream, Vp6Tables.ZeroRunUpdateProbabilities, value);
        _ = Alternate(stream, Vp6Tables.LaterCoefficientUpdateProbabilities, value);
    }

    /// <summary>Writes no vector probability updates.</summary>
    /// <param name="stream">The stream.</param>
    internal static void NoVectors(Vp6TestBoolStream stream)
    {
        foreach (var probability in Vp6Tables.VectorShortAndSignUpdateProbabilities)
        {
            stream.Bool(false, probability);
        }

        Unchanged(stream, Vp6Tables.ShortVectorTreeUpdateProbabilities);
        Unchanged(stream, Vp6Tables.LongVectorBitUpdateProbabilities);
    }

    /// <summary>Writes no coefficient probability updates.</summary>
    /// <param name="stream">The stream.</param>
    internal static void NoCoefficients(Vp6TestBoolStream stream)
    {
        Unchanged(stream, Vp6Tables.FirstCoefficientUpdateProbabilities);
        stream.Flag(false);
        Unchanged(stream, Vp6Tables.ZeroRunUpdateProbabilities);
        Unchanged(stream, Vp6Tables.LaterCoefficientUpdateProbabilities);
    }

    /// <summary>Writes an update for each update probability.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="updates">The update probabilities.</param>
    /// <param name="value">The probability the previous update wrote.</param>
    /// <returns>The last probability written.</returns>
    private static int Changed(Vp6TestBoolStream stream, ReadOnlySpan<byte> updates, int value)
    {
        foreach (var probability in updates)
        {
            stream.Bool(true, probability);
            value = WriteNextProbability(stream, value);
        }

        return value;
    }

    /// <summary>Writes an update for every other update probability.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="updates">The update probabilities.</param>
    /// <param name="value">The probability the previous update wrote.</param>
    /// <returns>The last probability written.</returns>
    private static int Alternate(Vp6TestBoolStream stream, ReadOnlySpan<byte> updates, int value)
    {
        for (var index = 0; index < updates.Length; index++)
        {
            var changes = (index & 1) == 0;
            stream.Bool(changes, updates[index]);
            if (changes)
            {
                value = WriteNextProbability(stream, value);
            }
        }

        return value;
    }

    /// <summary>Writes the next probability of a sequence that reaches both ends of the coded range.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="value">The previous probability.</param>
    /// <returns>The probability written; zero codes as one.</returns>
    private static int WriteNextProbability(Vp6TestBoolStream stream, int value)
    {
        var next = (value + ProbabilityStep) % (LargestProbability + 1);
        stream.Probability(next);
        return next;
    }

    /// <summary>Writes a "no update" decision for each update probability.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="updates">The update probabilities.</param>
    private static void Unchanged(Vp6TestBoolStream stream, ReadOnlySpan<byte> updates)
    {
        foreach (var probability in updates)
        {
            stream.Bool(false, probability);
        }
    }
}
