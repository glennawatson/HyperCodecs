// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Works out the picture order count of each picture from the low bits in its slice header (8.3.1).</summary>
internal sealed class H265PictureOrderCountState
{
    /// <summary>The picture order count of the previous picture of the lowest temporal sub-layer that other pictures may refer to.</summary>
    private int _previousTemporalIdentifier0;

    /// <summary>Forgets the previous picture, as at the start of a stream.</summary>
    internal void Reset() => _previousTemporalIdentifier0 = 0;

    /// <summary>Works out the picture order count of a picture.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="header">The slice segment header.</param>
    /// <param name="networkAbstractionLayerType">The NAL unit type.</param>
    /// <param name="temporalIdentifier">The temporal sub-layer of the picture.</param>
    /// <param name="noRandomAccessSkippedLeadingOutput">Whether the picture is an IRAP picture that starts a new coded video sequence.</param>
    /// <returns>The picture order count.</returns>
    internal int Compute(H265SequenceParameterSet sequenceParameterSet, H265SliceHeader header, int networkAbstractionLayerType, int temporalIdentifier, bool noRandomAccessSkippedLeadingOutput)
    {
        var maximumLeastSignificantBits = 1 << sequenceParameterSet.Log2MaximumPictureOrderCountLeastSignificantBits;
        var mostSignificantBits = 0;
        if (!(H265NetworkAbstractionLayer.IsIntraRandomAccessPoint(networkAbstractionLayerType) && noRandomAccessSkippedLeadingOutput))
        {
            var previousLeastSignificantBits = _previousTemporalIdentifier0 & (maximumLeastSignificantBits - 1);
            mostSignificantBits = MostSignificantBitsOf(
                header.PictureOrderCountLeastSignificantBits,
                previousLeastSignificantBits,
                _previousTemporalIdentifier0 - previousLeastSignificantBits,
                maximumLeastSignificantBits);
        }

        var pictureOrderCount = mostSignificantBits + header.PictureOrderCountLeastSignificantBits;
        if (temporalIdentifier == 0 && !IsLeading(networkAbstractionLayerType) && !H265NetworkAbstractionLayer.IsSubLayerNonReference(networkAbstractionLayerType))
        {
            _previousTemporalIdentifier0 = pictureOrderCount;
        }

        return pictureOrderCount;
    }

    /// <summary>Works out the high part of the picture order count (8-1).</summary>
    /// <param name="leastSignificantBits">The low bits of the current picture.</param>
    /// <param name="previousLeastSignificantBits">The low bits of the previous picture.</param>
    /// <param name="previousMostSignificantBits">The high part of the previous picture.</param>
    /// <param name="maximumLeastSignificantBits">The range of the low bits.</param>
    /// <returns>The high part.</returns>
    private static int MostSignificantBitsOf(int leastSignificantBits, int previousLeastSignificantBits, int previousMostSignificantBits, int maximumLeastSignificantBits)
    {
        var half = maximumLeastSignificantBits >> 1;
        if (leastSignificantBits < previousLeastSignificantBits && previousLeastSignificantBits - leastSignificantBits >= half)
        {
            return previousMostSignificantBits + maximumLeastSignificantBits;
        }

        return leastSignificantBits > previousLeastSignificantBits && leastSignificantBits - previousLeastSignificantBits > half
            ? previousMostSignificantBits - maximumLeastSignificantBits
            : previousMostSignificantBits;
    }

    /// <summary>Tells whether a NAL unit type is that of a RASL or RADL picture.</summary>
    /// <param name="networkAbstractionLayerType">The type.</param>
    /// <returns><see langword="true"/> for the leading picture types.</returns>
    private static bool IsLeading(int networkAbstractionLayerType) =>
        networkAbstractionLayerType is >= H265NetworkAbstractionLayer.RandomAccessDecodableLeadingN and <= H265NetworkAbstractionLayer.RandomAccessSkippedLeadingR;
}
