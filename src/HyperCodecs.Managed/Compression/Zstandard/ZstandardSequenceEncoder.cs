// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Encodes sequence symbols and transitions with the predefined Zstandard tables.</summary>
internal static class ZstandardSequenceEncoder
{
    /// <summary>The immutable inverse table for literal length codes.</summary>
    private static readonly ZstandardEncodeTable LiteralLengths = new(ZstandardSequenceCodes.DefaultLiterals, ZstandardSequenceCodes.PredefinedLengthAccuracy);

    /// <summary>The immutable inverse table for match offset codes.</summary>
    private static readonly ZstandardEncodeTable Offsets = new(ZstandardSequenceCodes.DefaultOffsets, ZstandardSequenceCodes.PredefinedOffsetAccuracy);

    /// <summary>The immutable inverse table for match length codes.</summary>
    private static readonly ZstandardEncodeTable MatchLengths = new(ZstandardSequenceCodes.DefaultMatches, ZstandardSequenceCodes.PredefinedLengthAccuracy);

    /// <summary>Encodes sequences in reverse order so the reader can decode from the first match to the last.</summary>
    /// <param name="matches">The nonempty sequence list in forward order.</param>
    /// <param name="destination">The remaining bytes of the compressed-block candidate.</param>
    /// <param name="token">Cancels encoding between matches.</param>
    /// <returns>The bytes of the encoded sequence stream, or zero if it cannot fit.</returns>
    internal static int Write(ReadOnlySpan<ZstandardEncodeMatch> matches, Span<byte> destination, CancellationToken token)
    {
        var bits = new ZstandardSequenceBitWriter(destination);
        var last = matches.Length - 1;
        var states = WriteLast(matches[last], ref bits);
        for (var index = last - 1; index >= 0; index--)
        {
            token.ThrowIfCancellationRequested();
            states = WritePreceding(matches[index], states, ref bits);
            if (bits.Overflowed)
            {
                return 0;
            }
        }

        bits.Write((uint)states.MatchLength, MatchLengths.Accuracy);
        bits.Write((uint)states.Offset, Offsets.Accuracy);
        bits.Write((uint)states.LiteralLength, LiteralLengths.Accuracy);
        return bits.Complete();
    }

    /// <summary>Writes the extra bits of the last match, which has no state transitions.</summary>
    /// <param name="match">The last match in the block.</param>
    /// <param name="bits">The forward-writing bitstream.</param>
    /// <returns>Decoder states for its three symbols.</returns>
    private static ZstandardSequenceStates WriteLast(in ZstandardEncodeMatch match, scoped ref ZstandardSequenceBitWriter bits)
    {
        var literals = ZstandardSequenceCodes.EncodeLiteralLength(match.LiteralLength);
        var length = ZstandardSequenceCodes.EncodeMatchLength(match.MatchLength);
        var offset = ZstandardSequenceCodes.EncodeDistance(match.Distance);
        bits.Write(literals.ExtraBits, literals.BitCount);
        bits.Write(length.ExtraBits, length.BitCount);
        bits.Write(offset.ExtraBits, offset.BitCount);
        return new(LiteralLengths.LastState(literals.Symbol), Offsets.LastState(offset.Symbol), MatchLengths.LastState(length.Symbol));
    }

    /// <summary>Writes the transitions to the already known states and then the current sequence's extra bits.</summary>
    /// <param name="match">The preceding match.</param>
    /// <param name="following">States of the following match.</param>
    /// <param name="bits">The forward-writing bitstream.</param>
    /// <returns>Decoder states for the preceding match.</returns>
    private static ZstandardSequenceStates WritePreceding(in ZstandardEncodeMatch match, ZstandardSequenceStates following, scoped ref ZstandardSequenceBitWriter bits)
    {
        var literals = ZstandardSequenceCodes.EncodeLiteralLength(match.LiteralLength);
        var length = ZstandardSequenceCodes.EncodeMatchLength(match.MatchLength);
        var offset = ZstandardSequenceCodes.EncodeDistance(match.Distance);
        var offsetState = Offsets.WritePrevious(offset.Symbol, following.Offset, ref bits);
        var matchState = MatchLengths.WritePrevious(length.Symbol, following.MatchLength, ref bits);
        var literalState = LiteralLengths.WritePrevious(literals.Symbol, following.LiteralLength, ref bits);
        bits.Write(literals.ExtraBits, literals.BitCount);
        bits.Write(length.ExtraBits, length.BitCount);
        bits.Write(offset.ExtraBits, offset.BitCount);
        return new(literalState, offsetState, matchState);
    }
}
