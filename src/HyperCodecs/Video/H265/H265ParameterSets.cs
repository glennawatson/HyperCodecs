// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace HyperCodecs.H265;

/// <summary>The sequence and picture parameter sets a stream has sent so far, by number.</summary>
internal sealed class H265ParameterSets
{
    /// <summary>The sequence parameter sets.</summary>
    private readonly Dictionary<int, H265SequenceParameterSet> _sequence = [];

    /// <summary>The picture parameter sets.</summary>
    private readonly Dictionary<int, H265PictureParameterSet> _picture = [];

    /// <summary>The NAL units the sequence parameter sets were read from, by number.</summary>
    private readonly Dictionary<int, byte[]> _sequenceBytes = [];

    /// <summary>The NAL units the picture parameter sets were read from, by number.</summary>
    private readonly Dictionary<int, byte[]> _pictureBytes = [];

    /// <summary>Stores a sequence parameter set, replacing any with the same number.</summary>
    /// <param name="sequenceParameterSet">The set.</param>
    /// <param name="networkAbstractionLayerUnit">The NAL unit it was read from, which is kept.</param>
    internal void Add(H265SequenceParameterSet sequenceParameterSet, byte[] networkAbstractionLayerUnit)
    {
        _sequence[sequenceParameterSet.Identifier] = sequenceParameterSet;
        _sequenceBytes[sequenceParameterSet.Identifier] = networkAbstractionLayerUnit;
    }

    /// <summary>Stores a picture parameter set, replacing any with the same number.</summary>
    /// <param name="pictureParameterSet">The set.</param>
    /// <param name="networkAbstractionLayerUnit">The NAL unit it was read from, which is kept.</param>
    internal void Add(H265PictureParameterSet pictureParameterSet, byte[] networkAbstractionLayerUnit)
    {
        _picture[pictureParameterSet.Identifier] = pictureParameterSet;
        _pictureBytes[pictureParameterSet.Identifier] = networkAbstractionLayerUnit;
    }

    /// <summary>Finds whether a NAL unit is the one a stored parameter set was read from, so reading it again would give the same set.</summary>
    /// <param name="isSequence"><see langword="true"/> for a sequence parameter set, <see langword="false"/> for a picture parameter set.</param>
    /// <param name="networkAbstractionLayerUnit">The NAL unit including its header.</param>
    /// <returns><see langword="true"/> when the set is already stored.</returns>
    internal bool IsStored(bool isSequence, ReadOnlySpan<byte> networkAbstractionLayerUnit)
    {
        foreach (var stored in (isSequence ? _sequenceBytes : _pictureBytes).Values)
        {
            if (networkAbstractionLayerUnit.SequenceEqual(stored))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the first sequence parameter set that was added.</summary>
    /// <returns>The set, or <see langword="null"/> when none was added.</returns>
    internal H265SequenceParameterSet? FirstSequenceParameterSet()
    {
        using var enumerator = _sequence.Values.GetEnumerator();
        return enumerator.MoveNext() ? enumerator.Current : null;
    }

    /// <summary>Finds the sets a slice uses, for a slice whose header was already read and so named sets that were sent.</summary>
    /// <param name="pictureParameterSetIdentifier">The picture parameter set number from the slice header.</param>
    /// <returns>The sets.</returns>
    /// <exception cref="InvalidDataException">The slice names a parameter set that was not sent.</exception>
    internal H265ParameterPair Find(int pictureParameterSetIdentifier) =>
        TryFind(pictureParameterSetIdentifier, out var pictureParameterSet, out var sequenceParameterSet)
            ? new(sequenceParameterSet, pictureParameterSet)
            : throw new InvalidDataException("A slice names a parameter set that was not sent.");

    /// <summary>Finds the sets a slice uses.</summary>
    /// <param name="pictureParameterSetIdentifier">The picture parameter set number from the slice header.</param>
    /// <param name="pictureParameterSet">Receives the picture parameter set.</param>
    /// <param name="sequenceParameterSet">Receives the sequence parameter set it names.</param>
    /// <returns><see langword="true"/> when both sets have been sent.</returns>
    internal bool TryFind(
        int pictureParameterSetIdentifier,
        [NotNullWhen(true)] out H265PictureParameterSet? pictureParameterSet,
        [NotNullWhen(true)] out H265SequenceParameterSet? sequenceParameterSet)
    {
        sequenceParameterSet = null;
        return _picture.TryGetValue(pictureParameterSetIdentifier, out pictureParameterSet) && _sequence.TryGetValue(pictureParameterSet.SequenceParameterSetIdentifier, out sequenceParameterSet);
    }
}
