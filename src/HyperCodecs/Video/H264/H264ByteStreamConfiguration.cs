// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.H264;

/// <summary>
/// Builds an H.264 track configuration from parameter sets carried in the stream itself, as MPEG transport streams and AVI files
/// carry them: the sequence and picture parameter sets of an access unit, each after a start code.
/// </summary>
internal static class H264ByteStreamConfiguration
{
    /// <summary>The bytes of the start code written before each set.</summary>
    private const int StartCodeLength = 4;

    /// <summary>Gathers the sequence and picture parameter sets of an access unit written with start codes.</summary>
    /// <param name="accessUnit">The access unit.</param>
    /// <returns>The sets, each after a four-byte start code, or an empty array when the access unit holds no sequence parameter set.</returns>
    internal static byte[] From(ReadOnlySpan<byte> accessUnit)
    {
        var length = 0;
        var hasSequenceSet = false;
        var position = 0;
        while (NetworkAbstractionLayerUnits.TryNextInByteStream(accessUnit, ref position, out var unit))
        {
            var type = H264NetworkAbstractionLayer.TypeOf(accessUnit[unit.Offset]);
            hasSequenceSet |= type == H264NetworkAbstractionLayer.SequenceParameterSet;
            length += type is H264NetworkAbstractionLayer.SequenceParameterSet or H264NetworkAbstractionLayer.PictureParameterSet ? StartCodeLength + unit.Length : 0;
        }

        if (!hasSequenceSet)
        {
            return [];
        }

        var configuration = new byte[length];
        var written = 0;
        position = 0;
        while (NetworkAbstractionLayerUnits.TryNextInByteStream(accessUnit, ref position, out var unit))
        {
            if (H264NetworkAbstractionLayer.TypeOf(accessUnit[unit.Offset]) is not (H264NetworkAbstractionLayer.SequenceParameterSet or H264NetworkAbstractionLayer.PictureParameterSet))
            {
                continue;
            }

            configuration[written + StartCodeLength - 1] = 1;
            accessUnit.Slice(unit.Offset, unit.Length).CopyTo(configuration.AsSpan(written + StartCodeLength));
            written += StartCodeLength + unit.Length;
        }

        return configuration;
    }

    /// <summary>Finds the visible picture size the first sequence parameter set of a byte stream configuration gives.</summary>
    /// <param name="configuration">The parameter sets, each after a start code.</param>
    /// <returns>The size, or <see langword="null"/> when there is no readable sequence parameter set.</returns>
    internal static ImageSize? SizeOf(ReadOnlySpan<byte> configuration)
    {
        var position = 0;
        while (NetworkAbstractionLayerUnits.TryNextInByteStream(configuration, ref position, out var unit))
        {
            var networkAbstractionLayer = configuration.Slice(unit.Offset, unit.Length);
            if (H264NetworkAbstractionLayer.TypeOf(networkAbstractionLayer[0]) == H264NetworkAbstractionLayer.SequenceParameterSet)
            {
                return SizeOfSequenceSet(networkAbstractionLayer);
            }
        }

        return null;
    }

    /// <summary>Reads the visible picture size of a sequence parameter set.</summary>
    /// <param name="networkAbstractionLayer">The set's NAL unit, header included.</param>
    /// <returns>The size, or <see langword="null"/> when the set is damaged.</returns>
    private static ImageSize? SizeOfSequenceSet(ReadOnlySpan<byte> networkAbstractionLayer)
    {
        var payload = ArrayPool<byte>.Shared.Rent(networkAbstractionLayer.Length);
        try
        {
            var length = NetworkAbstractionLayerUnits.Unescape(networkAbstractionLayer, payload, 1);
            return H264Decoder.VisibleSize(H264SequenceParameterSetReader.Read(payload.AsSpan(0, length)));
        }
        catch (InvalidDataException)
        {
            return null;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(payload);
        }
    }
}
