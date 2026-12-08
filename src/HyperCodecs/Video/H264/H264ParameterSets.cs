// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using HyperCodecs.Bits;

namespace HyperCodecs.H264;

/// <summary>The parameter sets a stream has sent so far. A picture parameter set is read when a slice first uses it, with the sequence parameter set it names.</summary>
[DebuggerDisplay("H264ParameterSets")]
internal sealed class H264ParameterSets
{
    /// <summary>The number of sequence parameter sets a stream can have.</summary>
    private const int SequenceParameterSetCount = 32;

    /// <summary>The number of picture parameter sets a stream can have.</summary>
    private const int PictureParameterSetCount = 256;

    /// <summary>The sequence parameter sets, by number.</summary>
    private readonly H264SequenceParameterSet?[] _sequenceParameterSet = new H264SequenceParameterSet?[SequenceParameterSetCount];

    /// <summary>The payloads of the sequence parameter sets, by number, as they were sent.</summary>
    private readonly byte[]?[] _sequenceParameterSetRaw = new byte[]?[SequenceParameterSetCount];

    /// <summary>The payloads of the picture parameter sets, by number, as they were sent.</summary>
    private readonly byte[]?[] _pictureParameterSetRaw = new byte[]?[PictureParameterSetCount];

    /// <summary>The picture parameter sets that have been read, by number.</summary>
    private readonly H264PictureParameterSet?[] _pictureParameterSet = new H264PictureParameterSet?[PictureParameterSetCount];

    /// <summary>Takes in a sequence parameter set.</summary>
    /// <param name="rawByteSequencePayload">The payload of its NAL unit.</param>
    /// <exception cref="InvalidDataException">The set is damaged.</exception>
    /// <exception cref="NotSupportedException">The set uses a feature this decoder does not read.</exception>
    internal void AddSequenceParameterSet(ReadOnlySpan<byte> rawByteSequencePayload)
    {
        // Streams repeat their sets before every key picture; a payload already stored is not read again.
        for (var identifier = 0; identifier < SequenceParameterSetCount; identifier++)
        {
            if (_sequenceParameterSetRaw[identifier] is { } stored && rawByteSequencePayload.SequenceEqual(stored))
            {
                return;
            }
        }

        var sequenceParameterSet = H264SequenceParameterSetReader.Read(rawByteSequencePayload);
        if (!sequenceParameterSet.Equals(_sequenceParameterSet[sequenceParameterSet.Identifier]))
        {
            // A picture parameter set was read with the old sequence set, so it is read again when next used.
            Array.Clear(_pictureParameterSet);
        }

        _sequenceParameterSet[sequenceParameterSet.Identifier] = sequenceParameterSet;
        _sequenceParameterSetRaw[sequenceParameterSet.Identifier] = rawByteSequencePayload.ToArray();
    }

    /// <summary>Takes in a picture parameter set.</summary>
    /// <param name="rawByteSequencePayload">The payload of its NAL unit.</param>
    /// <exception cref="InvalidDataException">The payload is damaged.</exception>
    internal void AddPictureParameterSet(ReadOnlySpan<byte> rawByteSequencePayload)
    {
        var reader = new MostSignificantBitReader(rawByteSequencePayload);
        var identifier = (int)ExponentialGolomb.ReadUnsigned(ref reader);
        if (identifier >= PictureParameterSetCount || reader.IsOverrun)
        {
            throw new InvalidDataException("An H.264 picture parameter set is damaged.");
        }

        if (_pictureParameterSetRaw[identifier] is { } stored && rawByteSequencePayload.SequenceEqual(stored))
        {
            return;
        }

        _pictureParameterSetRaw[identifier] = rawByteSequencePayload.ToArray();
        _pictureParameterSet[identifier] = null;
    }

    /// <summary>Gets the first sequence parameter set that was sent.</summary>
    /// <returns>The set, or <see langword="null"/> when none was sent.</returns>
    internal H264SequenceParameterSet? FirstSequenceParameterSet()
    {
        foreach (var sequenceParameterSet in _sequenceParameterSet)
        {
            if (sequenceParameterSet is not null)
            {
                return sequenceParameterSet;
            }
        }

        return null;
    }

    /// <summary>Gets a sequence parameter set.</summary>
    /// <param name="identifier">The set number.</param>
    /// <returns>The set, or <see langword="null"/> when none was sent.</returns>
    internal H264SequenceParameterSet? GetSequenceParameterSet(int identifier) => (uint)identifier < SequenceParameterSetCount ? _sequenceParameterSet[identifier] : null;

    /// <summary>Gets a picture parameter set, reading it if this is the first use.</summary>
    /// <param name="identifier">The set number.</param>
    /// <returns>The set, or <see langword="null"/> when none was sent or its sequence set is missing.</returns>
    /// <exception cref="InvalidDataException">The set is damaged.</exception>
    /// <exception cref="NotSupportedException">The set uses a feature this decoder does not read.</exception>
    internal H264PictureParameterSet? GetPictureParameterSet(int identifier)
    {
        if ((uint)identifier >= PictureParameterSetCount || _pictureParameterSetRaw[identifier] is not { } raw)
        {
            return null;
        }

        if (_pictureParameterSet[identifier] is { } cached)
        {
            return cached;
        }

        var sequenceParameterSet = GetSequenceParameterSet(H264PictureParameterSetReader.ReadSequenceIdentifier(raw));
        if (sequenceParameterSet is null)
        {
            return null;
        }

        var pictureParameterSet = H264PictureParameterSetReader.Read(raw, sequenceParameterSet);
        _pictureParameterSet[identifier] = pictureParameterSet;
        return pictureParameterSet;
    }
}
