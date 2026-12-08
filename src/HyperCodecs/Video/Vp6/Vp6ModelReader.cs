// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Resets and updates the adaptive VP6 probabilities (sections 10, 11.2, 12.2 and 13).</summary>
internal static class Vp6ModelReader
{
    /// <summary>The probability that a mode statistics set is replaced by a predefined one.</summary>
    private const int PredefinedModeProbability = 174;

    /// <summary>The probability that mode statistic changes follow.</summary>
    private const int ModeChangesProbability = 254;

    /// <summary>The probability that one mode statistic changes.</summary>
    private const int ModeChangeProbability = 205;

    /// <summary>The bits that select a predefined mode statistics set.</summary>
    private const int PredefinedModeBits = 4;

    /// <summary>The bits of a literal mode statistic change.</summary>
    private const int LiteralChangeBits = 7;

    /// <summary>The scale of a literal mode statistic change.</summary>
    private const int LiteralChangeScale = 4;

    /// <summary>The weight applied to the "different mode" statistics when building the mode tree.</summary>
    private const int ModeWeight = 100;

    /// <summary>The largest probability.</summary>
    private const int MaximumProbability = 255;

    /// <summary>The number of bands a scan order is built from.</summary>
    private const int ScanBands = 16;

    /// <summary>The bits of a coefficient band update.</summary>
    private const int BandBits = 4;

    /// <summary>The probability given to a node that a key picture does not update.</summary>
    private const int KeyDefaultProbability = 128;

    /// <summary>The rounding of the first-coefficient context lines.</summary>
    private const int LineRounding = 128;

    /// <summary>The terms of each first-coefficient context line: slope then constant.</summary>
    private const int LineTerms = 2;

    /// <summary>The shift of the first-coefficient context lines.</summary>
    private const int LineShift = 8;

    /// <summary>The first version whose transform choice counts the position after the last coded one: VP6.1.</summary>
    private const int TransformChoiceVersion = 7;

    /// <summary>Sets the defaults that a key picture starts from.</summary>
    /// <param name="stream">The stream.</param>
    internal static void Reset(Vp6Stream stream)
    {
        var model = stream.Model;
        Vp6Tables.DefaultShortVectorProbabilities.CopyTo(model.ShortVector);
        Vp6Tables.DefaultVectorSignProbabilities.CopyTo(model.VectorSign);
        Vp6Tables.DefaultModeStatistics.CopyTo(model.ModeStatistics);
        Vp6Tables.DefaultLongVectorBitProbabilities.CopyTo(model.LongVectorBits);
        Vp6Tables.DefaultShortVectorTreeProbabilities.CopyTo(model.ShortVectorTree);
        Vp6Tables.DefaultZeroRunProbabilities.CopyTo(model.ZeroRun);
        (stream.IsInterlaced ? Vp6Tables.InterlacedCoefficientBands : Vp6Tables.DefaultCoefficientBands).CopyTo(model.CoefficientBands);
        BuildScanOrder(model, stream.Version);
    }

    /// <summary>Reads the mode statistic updates and rebuilds the mode probabilities.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="model">The probabilities.</param>
    internal static void ReadModes(ref Vp6RangeDecoder decoder, Vp6Model model)
    {
        const int SetLength = Vp6Tables.ModeCount * Vp6Model.StatisticsPerMode;
        var statistics = model.ModeStatistics.AsSpan();
        for (var context = 0; context < Vp6Tables.ModeContextCount; context++)
        {
            var set = statistics.Slice(context * SetLength, SetLength);
            if (decoder.Read(PredefinedModeProbability))
            {
                var predefined = decoder.ReadLiteral(PredefinedModeBits);
                Vp6Tables.PredefinedModeStatistics.Slice(((predefined * Vp6Tables.ModeContextCount) + context) * SetLength, SetLength).CopyTo(set);
            }

            if (decoder.Read(ModeChangesProbability))
            {
                ReadModeChanges(ref decoder, set);
            }
        }

        for (var context = 0; context < Vp6Tables.ModeContextCount; context++)
        {
            const int ContextLength = Vp6Tables.ModeCount * Vp6Tables.ModeProbabilityCount;
            BuildModeProbabilities(statistics.Slice(context * SetLength, SetLength), model.ModeProbabilities.AsSpan(context * ContextLength, ContextLength));
        }
    }

    /// <summary>Reads the motion vector probability updates of section 11.2.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="model">The probabilities.</param>
    internal static void ReadVectors(ref Vp6RangeDecoder decoder, Vp6Model model)
    {
        var shortAndSign = Vp6Tables.VectorShortAndSignUpdateProbabilities;
        for (var component = 0; component < Vp6Model.Components; component++)
        {
            UpdateIfFlagged(ref decoder, shortAndSign[component * Vp6Model.Components], model.ShortVector, component);
            UpdateIfFlagged(ref decoder, shortAndSign[(component * Vp6Model.Components) + 1], model.VectorSign, component);
        }

        ReadUpdates(ref decoder, Vp6Tables.ShortVectorTreeUpdateProbabilities, model.ShortVectorTree);
        ReadUpdates(ref decoder, Vp6Tables.LongVectorBitUpdateProbabilities, model.LongVectorBits);
    }

    /// <summary>Reads the coefficient probability updates and prepares the tables the coefficient reader uses.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="stream">The stream.</param>
    /// <param name="isKey">Whether the picture is a key picture, whose unchanged nodes take a running default.</param>
    /// <param name="usesHuffman">Whether to build Huffman codes rather than first-coefficient context probabilities.</param>
    internal static void ReadCoefficients(ref Vp6RangeDecoder decoder, Vp6Stream stream, bool isKey, bool usesHuffman)
    {
        var model = stream.Model;

        // A key picture gives each node it does not update the last value read for that node, starting from 128; the running
        // values carry from the first-coefficient updates into the later-coefficient updates.
        Span<byte> running = stackalloc byte[Vp6Tables.TokenNodeCount];
        running.Fill(KeyDefaultProbability);
        var updates = Vp6Tables.FirstCoefficientUpdateProbabilities;
        for (var planeType = 0; planeType < Vp6Model.PlaneTypes; planeType++)
        {
            var nodes = model.FirstCoefficient.AsSpan(planeType * Vp6Tables.TokenNodeCount, Vp6Tables.TokenNodeCount);
            ReadNodes(ref decoder, updates.Slice(planeType * Vp6Tables.TokenNodeCount, Vp6Tables.TokenNodeCount), nodes, running, isKey);
        }

        if (decoder.ReadEven())
        {
            ReadScanOrder(ref decoder, stream);
        }

        ReadUpdates(ref decoder, Vp6Tables.ZeroRunUpdateProbabilities, model.ZeroRun);
        ReadLaterCoefficients(ref decoder, model, running, isKey);
        if (usesHuffman)
        {
            BuildHuffmanCodes(model);
            stream.ZeroBlockRuns.AsSpan().Clear();
        }
        else
        {
            BuildFirstCoefficientContexts(model);
        }
    }

    /// <summary>Rebuilds the order coefficients are coded in from the band of each zigzag position.</summary>
    /// <param name="model">The probabilities.</param>
    /// <param name="version">The encoder version.</param>
    internal static void BuildScanOrder(Vp6Model model, int version)
    {
        var bands = model.CoefficientBands;
        var order = model.IndexToPosition;
        order[0] = 0;
        var index = 1;
        for (var band = 0; band < ScanBands; band++)
        {
            for (var position = 1; position < Vp6Tables.BlockSize; position++)
            {
                if (bands[position] != band)
                {
                    continue;
                }

                order[index] = (byte)position;
                index++;
            }
        }

        var furthest = 0;
        var extra = version >= TransformChoiceVersion ? 1 : 0;
        for (index = 0; index < Vp6Tables.BlockSize; index++)
        {
            furthest = Math.Max(furthest, order[index]);
            model.TransformChoice[index] = (byte)(furthest + extra);
        }
    }

    /// <summary>Reads the changes to one context's mode statistics.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="set">The twenty statistics of the context.</param>
    private static void ReadModeChanges(ref Vp6RangeDecoder decoder, Span<byte> set)
    {
        for (var index = 0; index < set.Length; index++)
        {
            if (!decoder.Read(ModeChangeProbability))
            {
                continue;
            }

            var negative = decoder.ReadEven();
            var change = decoder.ReadTree(Vp6Tables.ModeStatisticChangeTree, Vp6Tables.ModeStatisticChangeProbabilities);
            if (change == 0)
            {
                change = LiteralChangeScale * decoder.ReadLiteral(LiteralChangeBits);
            }

            // The statistics are bytes and wrap as the reference decoder's do.
            set[index] = unchecked((byte)(set[index] + (negative ? -change : change)));
        }
    }

    /// <summary>Turns one context's mode statistics into the "same mode" probability and tree probabilities for each previous mode.</summary>
    /// <param name="statistics">The twenty statistics.</param>
    /// <param name="probabilities">Receives ten probabilities for each previous mode.</param>
    private static void BuildModeProbabilities(ReadOnlySpan<byte> statistics, Span<byte> probabilities)
    {
        Span<int> weights = stackalloc int[Vp6Tables.ModeCount];
        for (var mode = 0; mode < Vp6Tables.ModeCount; mode++)
        {
            weights[mode] = ModeWeight * statistics[(mode * Vp6Model.StatisticsPerMode) + 1];
        }

        for (var mode = 0; mode < Vp6Tables.ModeCount; mode++)
        {
            var same = statistics[mode * Vp6Model.StatisticsPerMode];
            var different = statistics[(mode * Vp6Model.StatisticsPerMode) + 1];
            var output = probabilities.Slice(mode * Vp6Tables.ModeProbabilityCount, Vp6Tables.ModeProbabilityCount);
            output[0] = (byte)(MaximumProbability - (MaximumProbability * same / (1 + same + different)));
            var saved = weights[mode];

            // The previous mode cannot follow itself through the tree, so its weight is left out.
            weights[mode] = 0;
            FillModeTree(weights, output);
            weights[mode] = saved;
        }
    }

    /// <summary>Fills the nine tree probabilities from the mode weights (figure 10).</summary>
    /// <param name="weights">The weight of each mode.</param>
    /// <param name="output">The ten probabilities; the first is left unchanged.</param>
    private static void FillModeTree(ReadOnlySpan<int> weights, Span<byte> output)
    {
        var noVector = weights[(int)Vp6Mode.InterNoVector];
        var intra = weights[(int)Vp6Mode.Intra];
        var delta = weights[(int)Vp6Mode.InterDelta];
        var nearest = weights[(int)Vp6Mode.InterNearest];
        var near = weights[(int)Vp6Mode.InterNear];
        var goldenNoVector = weights[(int)Vp6Mode.GoldenNoVector];
        var goldenDelta = weights[(int)Vp6Mode.GoldenDelta];
        var fourVectors = weights[(int)Vp6Mode.InterFourVectors];
        var goldenNearest = weights[(int)Vp6Mode.GoldenNearest];
        var goldenNear = weights[(int)Vp6Mode.GoldenNear];
        var previousOwn = noVector + delta;
        var previousNearby = nearest + near;
        var previous = previousOwn + previousNearby;
        var intraOrFour = intra + fourVectors;
        var goldenOwn = goldenNoVector + goldenDelta;
        var goldenNearby = goldenNearest + goldenNear;
        var golden = goldenOwn + goldenNearby;
        var other = intraOrFour + golden;
        output[1] = Split(previous, previous + other);
        output[2] = Split(previousOwn, previous);
        output[3] = Split(intraOrFour, other);
        output[4] = Split(noVector, previousOwn);
        output[5] = Split(nearest, previousNearby);
        output[6] = Split(intra, intraOrFour);
        output[7] = Split(goldenOwn, golden);
        output[8] = Split(goldenNoVector, goldenOwn);
        output[9] = Split(goldenNearest, goldenNearby);
    }

    /// <summary>Computes the probability of the zero branch of a mode tree node.</summary>
    /// <param name="zeroBranch">The weight of the zero branch.</param>
    /// <param name="total">The weight of both branches.</param>
    /// <returns>The probability.</returns>
    private static byte Split(int zeroBranch, int total) => (byte)(1 + (MaximumProbability * zeroBranch / (1 + total)));

    /// <summary>Reads node updates for the first or later coefficients, applying the key picture default.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="updates">The probability that each update follows.</param>
    /// <param name="nodes">The probabilities to update.</param>
    /// <param name="running">The running default per node.</param>
    /// <param name="isKey">Whether the picture is a key picture.</param>
    private static void ReadNodes(ref Vp6RangeDecoder decoder, ReadOnlySpan<byte> updates, scoped Span<byte> nodes, scoped Span<byte> running, bool isKey)
    {
        for (var node = 0; node < Vp6Tables.TokenNodeCount; node++)
        {
            if (decoder.Read(updates[node]))
            {
                running[node] = (byte)decoder.ReadProbability();
                nodes[node] = running[node];
            }
            else if (isKey)
            {
                nodes[node] = running[node];
            }
        }
    }

    /// <summary>Reads the later-coefficient node updates, ordered by previous value, then plane, then band.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="model">The probabilities.</param>
    /// <param name="running">The running default per node.</param>
    /// <param name="isKey">Whether the picture is a key picture.</param>
    private static void ReadLaterCoefficients(ref Vp6RangeDecoder decoder, Vp6Model model, scoped Span<byte> running, bool isKey)
    {
        var updates = Vp6Tables.LaterCoefficientUpdateProbabilities;
        var updateOffset = 0;
        for (var previousValue = 0; previousValue < Vp6Tables.PreviousValueContextCount; previousValue++)
        {
            for (var planeType = 0; planeType < Vp6Model.PlaneTypes; planeType++)
            {
                for (var band = 0; band < Vp6Tables.BandCount; band++)
                {
                    var nodes = model.LaterCoefficient.AsSpan(Vp6Model.LaterOffset(planeType, previousValue, band), Vp6Tables.TokenNodeCount);
                    ReadNodes(ref decoder, updates.Slice(updateOffset, Vp6Tables.TokenNodeCount), nodes, running, isKey);
                    updateOffset += Vp6Tables.TokenNodeCount;
                }
            }
        }
    }

    /// <summary>Reads changes to the band of each coefficient position and rebuilds the scan order.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="stream">The stream.</param>
    private static void ReadScanOrder(ref Vp6RangeDecoder decoder, Vp6Stream stream)
    {
        var bands = stream.Model.CoefficientBands;
        var updates = Vp6Tables.CoefficientBandUpdateProbabilities;
        for (var position = 1; position < Vp6Tables.BlockSize; position++)
        {
            if (decoder.Read(updates[position]))
            {
                bands[position] = (byte)decoder.ReadLiteral(BandBits);
            }
        }

        BuildScanOrder(stream.Model, stream.Version);
    }

    /// <summary>Reads a list of optional probability updates.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="updates">The probability that each update follows.</param>
    /// <param name="probabilities">The probabilities to update.</param>
    private static void ReadUpdates(ref Vp6RangeDecoder decoder, ReadOnlySpan<byte> updates, Span<byte> probabilities)
    {
        for (var index = 0; index < probabilities.Length; index++)
        {
            UpdateIfFlagged(ref decoder, updates[index], probabilities, index);
        }
    }

    /// <summary>Reads one optional probability update.</summary>
    /// <param name="decoder">The range decoder.</param>
    /// <param name="flagProbability">The probability that the update follows.</param>
    /// <param name="probabilities">The probabilities.</param>
    /// <param name="index">The probability to update.</param>
    private static void UpdateIfFlagged(ref Vp6RangeDecoder decoder, int flagProbability, Span<byte> probabilities, int index)
    {
        if (decoder.Read(flagProbability))
        {
            probabilities[index] = (byte)decoder.ReadProbability();
        }
    }

    /// <summary>Derives the first-coefficient probabilities for each neighbour context from the straight-line equations of section 13.2.</summary>
    /// <param name="model">The probabilities.</param>
    private static void BuildFirstCoefficientContexts(Vp6Model model)
    {
        var lines = Vp6Tables.FirstCoefficientContextLines;
        for (var planeType = 0; planeType < Vp6Model.PlaneTypes; planeType++)
        {
            var first = model.FirstCoefficient.AsSpan(planeType * Vp6Tables.TokenNodeCount, Vp6Tables.TokenNodeCount);
            for (var context = 0; context < Vp6Tables.PreviousValueContextCount; context++)
            {
                var outputStart = ((planeType * Vp6Tables.PreviousValueContextCount) + context) * Vp6Tables.FirstCoefficientContextNodeCount;
                var output = model.FirstCoefficientContext.AsSpan(outputStart, Vp6Tables.FirstCoefficientContextNodeCount);
                for (var node = 0; node < Vp6Tables.FirstCoefficientContextNodeCount; node++)
                {
                    var line = ((context * Vp6Tables.FirstCoefficientContextNodeCount) + node) * LineTerms;
                    var value = (((first[node] * lines[line]) + LineRounding) >> LineShift) + lines[line + 1];
                    output[node] = (byte)Math.Clamp(value, 1, MaximumProbability);
                }
            }
        }
    }

    /// <summary>Builds every Huffman code from the current probabilities.</summary>
    /// <param name="model">The probabilities.</param>
    private static void BuildHuffmanCodes(Vp6Model model)
    {
        for (var planeType = 0; planeType < Vp6Model.PlaneTypes; planeType++)
        {
            model.FirstCoefficientCodes[planeType].Build(model.FirstCoefficient.AsSpan(planeType * Vp6Tables.TokenNodeCount, Vp6Tables.TokenNodeCount), Vp6Tables.TokenHuffmanBranches);
            model.ZeroRunCodes[planeType].Build(model.ZeroRun.AsSpan(planeType * Vp6Tables.ZeroRunNodeCount, Vp6Tables.ZeroRunNodeCount), Vp6Tables.ZeroRunHuffmanBranches);
            for (var previousValue = 0; previousValue < Vp6Tables.PreviousValueContextCount; previousValue++)
            {
                for (var band = 0; band < Vp6Tables.HuffmanBandCount; band++)
                {
                    model.LaterCoefficientCodes[Vp6Model.LaterCodeIndex(planeType, previousValue, band)].Build(
                        model.LaterCoefficient.AsSpan(Vp6Model.LaterOffset(planeType, previousValue, band), Vp6Tables.TokenNodeCount),
                        Vp6Tables.TokenHuffmanBranches);
                }
            }
        }
    }
}
