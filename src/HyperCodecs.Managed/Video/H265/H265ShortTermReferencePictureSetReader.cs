// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.H265;

/// <summary>Reads short-term reference picture sets, st_ref_pic_set(), including the sets predicted from an earlier set.</summary>
internal static class H265ShortTermReferencePictureSetReader
{
    /// <summary>The flags of a set predicted from the largest set: one for each picture and one for the offset.</summary>
    private const int MaximumFlags = (H265ShortTermReferencePictureSet.MaximumPictures * 2) + 1;

    /// <summary>Reads one set.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="index">The number of the set; sets in a slice header use the count of the sets in the sequence parameter set.</param>
    /// <param name="count">The number of sets in the sequence parameter set.</param>
    /// <param name="sets">The sets read so far from the sequence parameter set.</param>
    /// <param name="target">Receives the set; what it held is replaced.</param>
    /// <exception cref="InvalidDataException">The set is damaged.</exception>
    internal static void Read(ref MostSignificantBitReader reader, int index, int count, List<H265ShortTermReferencePictureSet> sets, H265ShortTermReferencePictureSet target)
    {
        target.Clear();
        var predicted = index != 0 && reader.ReadBit();
        if (predicted)
        {
            ReadPredicted(ref reader, index, count, sets, target);
            return;
        }

        ReadExplicit(ref reader, target);
    }

    /// <summary>Reads a set whose distances are coded directly.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="target">Receives the set.</param>
    /// <exception cref="InvalidDataException">The set is too large.</exception>
    private static void ReadExplicit(ref MostSignificantBitReader reader, H265ShortTermReferencePictureSet target)
    {
        var negative = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var positive = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (negative > H265ShortTermReferencePictureSet.MaximumPictures || positive > H265ShortTermReferencePictureSet.MaximumPictures)
        {
            throw new InvalidDataException("A short-term reference picture set is too large.");
        }

        target.Resize(negative, positive);
        var previous = 0;
        for (var index = 0; index < negative; index++)
        {
            previous -= 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
            target.SetEarlier(index, previous, reader.ReadBit());
        }

        previous = 0;
        for (var outerIndex = 0; outerIndex < positive; outerIndex++)
        {
            previous += 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
            target.SetLater(outerIndex, previous, reader.ReadBit());
        }
    }

    /// <summary>Reads a set that is the set it refers to, with every distance moved by one offset.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="index">The number of the set.</param>
    /// <param name="count">The number of sets in the sequence parameter set.</param>
    /// <param name="sets">The sets read so far.</param>
    /// <param name="target">Receives the set.</param>
    /// <exception cref="InvalidDataException">The set refers to a set that does not exist.</exception>
    private static void ReadPredicted(ref MostSignificantBitReader reader, int index, int count, List<H265ShortTermReferencePictureSet> sets, H265ShortTermReferencePictureSet target)
    {
        var deltaIndex = index == count ? 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader) : 1;
        var referenceIndex = index - deltaIndex;

        // Both callers hold at least the sets before this one and a distance of at least 1 steps back from this one, so only a negative index is possible.
        if (referenceIndex < 0)
        {
            throw new InvalidDataException("A short-term reference picture set refers to a set that does not exist.");
        }

        var negativeSign = reader.ReadBit();
        var absolute = 1 + (int)ExponentialGolomb.ReadUnsigned(ref reader);
        var deltaReferencePictureSet = negativeSign ? -absolute : absolute;
        var source = sets[referenceIndex];
        var entries = source.Count;
        Span<bool> used = stackalloc bool[MaximumFlags];
        Span<bool> useDelta = stackalloc bool[MaximumFlags];
        for (var innerIndex = 0; innerIndex <= entries; innerIndex++)
        {
            used[innerIndex] = reader.ReadBit();
            useDelta[innerIndex] = used[innerIndex] || reader.ReadBit();
        }

        new H265ReferencePictureSetPrediction(source, deltaReferencePictureSet, used, useDelta).Derive(target);
    }
}
