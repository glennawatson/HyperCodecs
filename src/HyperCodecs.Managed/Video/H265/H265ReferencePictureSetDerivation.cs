// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Works out which pictures of the buffer the current picture may refer to and marks the rest as unused (8.3.2).</summary>
internal static class H265ReferencePictureSetDerivation
{
    /// <summary>Derives the reference picture set of a picture.</summary>
    /// <param name="set">Receives the pictures the current picture may use; it is emptied first.</param>
    /// <param name="decodedPictureBuffer">The decoded picture buffer.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="header">The slice segment header.</param>
    /// <param name="pictureOrderCount">The picture order count of the current picture.</param>
    /// <param name="instantaneousDecodingRefresh">Whether the current picture is an IDR picture, which refers to nothing.</param>
    /// <param name="makeMissing">Makes a stand-in picture with a given order count, for a reference that is not in the buffer.</param>
    internal static void Derive(
        H265ReferencePictureSet set,
        H265DecodedPictureBuffer decodedPictureBuffer,
        H265SequenceParameterSet sequenceParameterSet,
        H265SliceHeader header,
        int pictureOrderCount,
        bool instantaneousDecodingRefresh,
        Func<int, H265Picture> makeMissing)
    {
        set.Clear();

        // An instantaneous decoding refresh picture refers to nothing, and the decoder has already emptied the buffer for it.
        if (instantaneousDecodingRefresh)
        {
            return;
        }

        foreach (var picture in decodedPictureBuffer.Pictures)
        {
            picture.IsKept = false;
        }

        FindLongTerm(set.LongTermCurrent, decodedPictureBuffer, header, pictureOrderCount, 1 << sequenceParameterSet.Log2MaximumPictureOrderCountLeastSignificantBits, makeMissing);
        var referencePictureSet = header.ShortTerm;
        FindShortTerm(set.ShortTermCurrentBefore, decodedPictureBuffer, referencePictureSet.DeltaPictureOrderCountS0, referencePictureSet.UsedS0, pictureOrderCount, makeMissing);
        FindShortTerm(set.ShortTermCurrentAfter, decodedPictureBuffer, referencePictureSet.DeltaPictureOrderCountS1, referencePictureSet.UsedS1, pictureOrderCount, makeMissing);
        foreach (var picture in decodedPictureBuffer.Pictures)
        {
            if (!picture.IsKept)
            {
                picture.ReferenceState = 0;
            }
        }
    }

    /// <summary>Finds a picture used for reference by its picture order count.</summary>
    /// <param name="decodedPictureBuffer">The decoded picture buffer.</param>
    /// <param name="pictureOrderCount">The count, or only its low bits when a mask is given.</param>
    /// <param name="mask">A mask for the low bits to compare, or -1 to compare the whole count.</param>
    /// <returns>The picture, or <see langword="null"/>.</returns>
    internal static H265Picture? FindReference(H265DecodedPictureBuffer decodedPictureBuffer, int pictureOrderCount, int mask)
    {
        var pictures = decodedPictureBuffer.Pictures;
        for (var index = 0; index < pictures.Count; index++)
        {
            var candidate = pictures[index];
            if (candidate.ReferenceState != 0 && (mask < 0 ? candidate.PictureOrderCount == pictureOrderCount : (candidate.PictureOrderCount & mask) == pictureOrderCount))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Finds the long-term pictures the slice header names, marking them long-term.</summary>
    /// <param name="used">Receives the pictures the current picture uses.</param>
    /// <param name="decodedPictureBuffer">The decoded picture buffer.</param>
    /// <param name="header">The slice segment header.</param>
    /// <param name="pictureOrderCount">The current picture order count.</param>
    /// <param name="maximumLeastSignificantBits">The range of the low bits of the picture order count.</param>
    /// <param name="makeMissing">Makes a stand-in for a missing picture.</param>
    private static void FindLongTerm(
        List<H265Picture> used,
        H265DecodedPictureBuffer decodedPictureBuffer,
        H265SliceHeader header,
        int pictureOrderCount,
        int maximumLeastSignificantBits,
        Func<int, H265Picture> makeMissing)
    {
        foreach (var entry in header.LongTerm)
        {
            var target = entry.PictureOrderCountLeastSignificantBits;
            if (entry.MostSignificantBitsPresent)
            {
                target += pictureOrderCount - (entry.DeltaPictureOrderCountMostSignificantBitsCycle * maximumLeastSignificantBits) - (pictureOrderCount & (maximumLeastSignificantBits - 1));
            }

            var picture = FindReference(decodedPictureBuffer, target, entry.MostSignificantBitsPresent ? -1 : maximumLeastSignificantBits - 1) ?? CreateMissing(
                decodedPictureBuffer,
                makeMissing,
                target);
            picture.ReferenceState = H265Picture.LongTerm;
            picture.IsKept = true;
            if (entry.Used)
            {
                used.Add(picture);
            }
        }
    }

    /// <summary>Finds the short-term pictures of one side of the set.</summary>
    /// <param name="used">Receives the pictures the current picture uses.</param>
    /// <param name="decodedPictureBuffer">The decoded picture buffer.</param>
    /// <param name="deltas">The picture order count distances.</param>
    /// <param name="usedFlags">Whether the current picture refers to each.</param>
    /// <param name="pictureOrderCount">The current picture order count.</param>
    /// <param name="makeMissing">Makes a stand-in for a missing picture.</param>
    private static void FindShortTerm(
        List<H265Picture> used,
        H265DecodedPictureBuffer decodedPictureBuffer,
        ReadOnlySpan<int> deltas,
        ReadOnlySpan<bool> usedFlags,
        int pictureOrderCount,
        Func<int, H265Picture> makeMissing)
    {
        for (var index = 0; index < deltas.Length; index++)
        {
            var target = pictureOrderCount + deltas[index];
            var picture = FindShortTermAt(decodedPictureBuffer, target) ?? CreateMissing(decodedPictureBuffer, makeMissing, target);
            picture.IsKept = true;
            if (usedFlags[index])
            {
                used.Add(picture);
            }
        }
    }

    /// <summary>Finds a short-term reference picture by its picture order count.</summary>
    /// <param name="decodedPictureBuffer">The decoded picture buffer.</param>
    /// <param name="pictureOrderCount">The count.</param>
    /// <returns>The picture, or <see langword="null"/>.</returns>
    private static H265Picture? FindShortTermAt(H265DecodedPictureBuffer decodedPictureBuffer, int pictureOrderCount)
    {
        var pictures = decodedPictureBuffer.Pictures;
        for (var index = 0; index < pictures.Count; index++)
        {
            if (pictures[index].ReferenceState == H265Picture.ShortTerm && pictures[index].PictureOrderCount == pictureOrderCount)
            {
                return pictures[index];
            }
        }

        return null;
    }

    /// <summary>Makes a stand-in for a reference picture that is missing and adds it to the buffer.</summary>
    /// <param name="decodedPictureBuffer">The decoded picture buffer.</param>
    /// <param name="makeMissing">Makes the picture.</param>
    /// <param name="pictureOrderCount">Its picture order count.</param>
    /// <returns>The picture.</returns>
    private static H265Picture CreateMissing(H265DecodedPictureBuffer decodedPictureBuffer, Func<int, H265Picture> makeMissing, int pictureOrderCount)
    {
        var picture = makeMissing(pictureOrderCount);
        decodedPictureBuffer.Pictures.Add(picture);
        return picture;
    }
}
