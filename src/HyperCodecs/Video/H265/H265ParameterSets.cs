// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The sequence and picture parameter sets a stream has sent so far, by number.</summary>
internal sealed class H265ParameterSets
{
    /// <summary>The sequence parameter sets.</summary>
    private readonly Dictionary<int, H265Sps> _sequence = [];

    /// <summary>The picture parameter sets.</summary>
    private readonly Dictionary<int, H265Pps> _picture = [];

    /// <summary>The NAL units the sequence parameter sets were read from, by number.</summary>
    private readonly Dictionary<int, byte[]> _sequenceBytes = [];

    /// <summary>The NAL units the picture parameter sets were read from, by number.</summary>
    private readonly Dictionary<int, byte[]> _pictureBytes = [];

    /// <summary>Stores a sequence parameter set, replacing any with the same number.</summary>
    /// <param name="sequenceParameterSet">The set.</param>
    /// <param name="nalUnit">The NAL unit it was read from, which is kept.</param>
    internal void Add(H265Sps sequenceParameterSet, byte[] nalUnit)
    {
        _sequence[sequenceParameterSet.Id] = sequenceParameterSet;
        _sequenceBytes[sequenceParameterSet.Id] = nalUnit;
    }

    /// <summary>Stores a picture parameter set, replacing any with the same number.</summary>
    /// <param name="pictureParameterSet">The set.</param>
    /// <param name="nalUnit">The NAL unit it was read from, which is kept.</param>
    internal void Add(H265Pps pictureParameterSet, byte[] nalUnit)
    {
        _picture[pictureParameterSet.Id] = pictureParameterSet;
        _pictureBytes[pictureParameterSet.Id] = nalUnit;
    }

    /// <summary>Finds whether a NAL unit is the one a stored parameter set was read from, so reading it again would give the same set.</summary>
    /// <param name="isSequence"><see langword="true"/> for a sequence parameter set, <see langword="false"/> for a picture parameter set.</param>
    /// <param name="nalUnit">The NAL unit including its header.</param>
    /// <returns><see langword="true"/> when the set is already stored.</returns>
    internal bool IsStored(bool isSequence, ReadOnlySpan<byte> nalUnit)
    {
        foreach (var stored in (isSequence ? _sequenceBytes : _pictureBytes).Values)
        {
            if (nalUnit.SequenceEqual(stored))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the first sequence parameter set that was added.</summary>
    /// <returns>The set, or <see langword="null"/> when none was added.</returns>
    internal H265Sps? FirstSps()
    {
        using var enumerator = _sequence.Values.GetEnumerator();
        return enumerator.MoveNext() ? enumerator.Current : null;
    }

    /// <summary>Finds the sets a slice uses.</summary>
    /// <param name="ppsId">The picture parameter set number from the slice header.</param>
    /// <param name="pictureParameterSet">Receives the picture parameter set.</param>
    /// <param name="sequenceParameterSet">Receives the sequence parameter set it names.</param>
    /// <returns><see langword="true"/> when both sets have been sent.</returns>
    internal bool TryFind(int ppsId, out H265Pps pictureParameterSet, out H265Sps sequenceParameterSet)
    {
        sequenceParameterSet = null!;
        return _picture.TryGetValue(ppsId, out pictureParameterSet!) && _sequence.TryGetValue(pictureParameterSet.SpsId, out sequenceParameterSet!);
    }
}
