// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.Images.JpegXr;

/// <summary>The adaptive entropy models for the average band in T.832 sections 8.7.11 to 8.7.14.</summary>
internal static class JpegXrAverageEntropy
{
    /// <summary>The luma presence bit in the decoded component mask.</summary>
    internal const int LumaMask = 4;

    /// <summary>The first chroma presence bit in the decoded component mask.</summary>
    internal const int FirstChromaMask = 2;

    /// <summary>The macroblock interval for reconsidering the entropy prefix table.</summary>
    internal const int ContextPeriod = 16;

    /// <summary>The refinement bit count before any macroblocks train the model.</summary>
    private const int InitialBits = 8;

    /// <summary>The weighted coefficient presence toward which the model adapts.</summary>
    private const int ModelTarget = 70;

    /// <summary>The model weight of a nonzero entropy-coded luma level.</summary>
    private const int LumaWeight = 240;

    /// <summary>The model weight per nonzero entropy-coded 4:4:4 chroma level.</summary>
    private const int ChromaWeight = 120;

    /// <summary>The adjustment toward zero when a model delta is outside the dead band.</summary>
    private const int StateStep = 4;

    /// <summary>The shift from a weighted presence error to a model state delta.</summary>
    private const int StateShift = 2;

    /// <summary>The threshold for changing a refinement width or prefix table.</summary>
    private const int ModelThreshold = 8;

    /// <summary>The greatest permitted refinement bit count.</summary>
    private const int ModelLimit = 15;

    /// <summary>The maximum magnitude of a prefix-table discriminator between updates.</summary>
    private const int TableLimit = 64;

    /// <summary>The width and minimum value of an escape-length field.</summary>
    private const int EscapeLengthBits = 4;

    /// <summary>The extra bits used when the first escape field saturates.</summary>
    private const int EscapeExtensionBits = 2;

    /// <summary>The last extension field for the longest escape lengths.</summary>
    private const int ExtendedEscapeBits = 3;

    /// <summary>The first escape length that carries an extension.</summary>
    private const int FirstEscapeThreshold = 19;

    /// <summary>The extended escape length that carries the final extension.</summary>
    private const int SecondEscapeThreshold = 22;

    /// <summary>The level offset common to all escaped magnitudes.</summary>
    private const int EscapeBase = 2;

    /// <summary>The joint nonzero-level mask codebook for the three components.</summary>
    private static readonly PrefixCodeTable Presence = new(
        JpegXrAverageCodebook.PresenceLengths,
        JpegXrAverageCodebook.PresenceCodes);

    /// <summary>The initial codebook for the entropy-coded portion of an absolute level.</summary>
    private static readonly PrefixCodeTable Levels0 = new(
        JpegXrAverageCodebook.LevelLengths0,
        JpegXrAverageCodebook.LevelCodes0);

    /// <summary>The alternate codebook favored by smaller absolute levels.</summary>
    private static readonly PrefixCodeTable Levels1 = new(
        JpegXrAverageCodebook.LevelLengths1,
        JpegXrAverageCodebook.LevelCodes1);

    /// <summary>Creates the two independent luma and chroma models at the start of a tile.</summary>
    /// <returns>The initial state for one component group.</returns>
    internal static JpegXrAverageEntropyAverageModel CreateModel() => new(InitialBits, 0, 0, false);

    /// <summary>Reads signed prediction residuals and updates the models for the next macroblock.</summary>
    /// <param name="reader">The bits at the start of the macroblock.</param>
    /// <param name="luma">The adaptive luma context.</param>
    /// <param name="chroma">The shared adaptive context of the two chroma channels.</param>
    /// <param name="color">Whether the plane carries both chroma channels.</param>
    /// <returns>The prediction residuals after entropy decoding.</returns>
    internal static JpegXrCoefficients Read(ref MostSignificantBitReader reader, ref JpegXrAverageEntropyAverageModel luma, ref JpegXrAverageEntropyAverageModel chroma, bool color)
    {
        if (!color)
        {
            var present = reader.ReadBit();
            var gray = ReadCoefficient(ref reader, ref luma, present);
            luma = UpdateBits(luma, present ? LumaWeight : 0);
            return new(gray, 0, 0);
        }

        var presence = Presence.Decode(ref reader);
        var y = ReadCoefficient(ref reader, ref luma, (presence & LumaMask) != 0);
        var firstChroma = ReadCoefficient(ref reader, ref chroma, (presence & FirstChromaMask) != 0);
        var secondChroma = ReadCoefficient(ref reader, ref chroma, (presence & 1) != 0);
        UpdateColourModels(presence, ref luma, ref chroma);
        return new(y, firstChroma, secondChroma);
    }

    /// <summary>Updates the average refinement widths after one YUV444 macroblock.</summary>
    /// <param name="presence">The mask of channels with a nonzero coded high magnitude.</param>
    /// <param name="luma">The luma refinement model.</param>
    /// <param name="chroma">The refinement model shared by the chroma channels.</param>
    internal static void UpdateColourModels(int presence, ref JpegXrAverageEntropyAverageModel luma, ref JpegXrAverageEntropyAverageModel chroma)
    {
        luma = UpdateBits(luma, (presence & LumaMask) != 0 ? LumaWeight : 0);
        chroma = UpdateBits(chroma, BitOperations.PopCount((uint)(presence & (FirstChromaMask | 1))) * ChromaWeight);
    }

    /// <summary>Trains the level table discriminator from a symbol in Table 86.</summary>
    /// <param name="model">The current component group model.</param>
    /// <param name="symbol">The chosen level code table index.</param>
    /// <returns>The updated model used to select later prefix tables.</returns>
    internal static JpegXrAverageEntropyAverageModel ObserveLevel(JpegXrAverageEntropyAverageModel model, int symbol) =>
        model with { Discriminant = model.Discriminant + (1 - Math.Min(symbol, EscapeBase)) };

    /// <summary>Changes the prefix table when adaptation crosses a threshold.</summary>
    /// <param name="model">The context after the current macroblock.</param>
    /// <returns>The context to use in the next macroblock.</returns>
    internal static JpegXrAverageEntropyAverageModel AdaptTable(JpegXrAverageEntropyAverageModel model)
    {
        var second = model.SecondTable ? model.Discriminant >= -ModelThreshold : model.Discriminant > ModelThreshold;
        var discriminant = model.SecondTable == second ? Math.Clamp(model.Discriminant, -TableLimit, TableLimit) : 0;
        return model with { SecondTable = second, Discriminant = discriminant };
    }

    /// <summary>Combines the entropy-coded magnitude, refinement bits, and sign.</summary>
    /// <param name="reader">The bits after this coefficient's presence indicator.</param>
    /// <param name="model">The context for its component group.</param>
    /// <param name="present">Whether the entropy-coded high portion is present.</param>
    /// <returns>The signed coefficient residual.</returns>
    private static int ReadCoefficient(ref MostSignificantBitReader reader, ref JpegXrAverageEntropyAverageModel model, bool present)
    {
        var level = present ? ReadLevel(ref reader, ref model) : 0;
        var magnitude = ((long)level << model.Bits) | reader.Read(model.Bits);
        var coefficient = magnitude != 0 && reader.ReadBit() ? -magnitude : magnitude;
        return JpegXrCoefficients.CheckRange(coefficient);
    }

    /// <summary>Reads the high portion of the coefficient magnitude and trains its prefix table model.</summary>
    /// <param name="reader">The bits at the level symbol.</param>
    /// <param name="model">The model whose discriminator tracks levels.</param>
    /// <returns>The remapped high portion of the magnitude.</returns>
    private static int ReadLevel(ref MostSignificantBitReader reader, ref JpegXrAverageEntropyAverageModel model)
    {
        var symbol = (model.SecondTable ? Levels1 : Levels0).Decode(ref reader);
        model = ObserveLevel(model, symbol);
        if (symbol < JpegXrAverageCodebook.LevelBase.Length)
        {
            return JpegXrAverageCodebook.LevelBase[symbol] - 1 + (int)reader.Read(JpegXrAverageCodebook.LevelRefinement[symbol]);
        }

        var length = ReadEscapeLength(ref reader);
        return (1 << length) + (int)reader.Read(length) + EscapeBase - 1;
    }

    /// <summary>Resolves the one-to-three fields that specify an escaped level width.</summary>
    /// <param name="reader">The bits after the escape level symbol.</param>
    /// <returns>The number of magnitude-extension bits.</returns>
    private static int ReadEscapeLength(ref MostSignificantBitReader reader)
    {
        var length = (int)reader.Read(EscapeLengthBits) + EscapeLengthBits;
        if (length == FirstEscapeThreshold)
        {
            length += (int)reader.Read(EscapeExtensionBits);
        }

        return length == SecondEscapeThreshold ? length + (int)reader.Read(ExtendedEscapeBits) : length;
    }

    /// <summary>Adapts the refinement bit count to the weighted coefficient presence.</summary>
    /// <param name="model">The current component context.</param>
    /// <param name="weight">The sum of the weights of the present coefficients.</param>
    /// <returns>The model to use at the next macroblock.</returns>
    private static JpegXrAverageEntropyAverageModel UpdateBits(JpegXrAverageEntropyAverageModel model, int weight)
    {
        var delta = (weight - ModelTarget) >> StateShift;

        // The weights are 0, 120 or 240 against a target of 70, so the delta is never inside the dead band.
        return delta <= -ModelThreshold
            ? AdaptBits(model, Math.Max(delta + StateStep, -ModelLimit - 1), -1)
            : AdaptBits(model, Math.Min(delta - StateStep, ModelLimit), 1);
    }

    /// <summary>Updates the refinement width when accumulated evidence crosses a threshold.</summary>
    /// <param name="model">The current component context.</param>
    /// <param name="delta">The clamped state change derived from this macroblock.</param>
    /// <param name="direction">The sign of the state change.</param>
    /// <returns>The new model with a bounded refinement width and state.</returns>
    private static JpegXrAverageEntropyAverageModel AdaptBits(JpegXrAverageEntropyAverageModel model, int delta, int direction)
    {
        var state = model.State + delta;
        var threshold = direction * ModelThreshold;
        if (direction * state <= ModelThreshold)
        {
            return model with { State = state };
        }

        var bits = Math.Clamp(model.Bits + direction, 0, ModelLimit);
        return model with { State = model.Bits == bits ? threshold : 0, Bits = bits };
    }
}
