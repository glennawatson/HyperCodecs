// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Containers.MpegTs;

/// <summary>Makes the packets of an H.264 stream, one access unit for each packetized elementary stream packet as ISO/IEC 13818-1, 2.14 has writers align them.</summary>
internal static class MpegTsH264Track
{
    /// <summary>Makes the track from an access unit's parameter sets.</summary>
    /// <param name="accessUnit">The access unit.</param>
    /// <param name="number">The track number.</param>
    /// <returns>The track, or <see langword="null"/> when the access unit has no readable sequence parameter set.</returns>
    internal static MediaTrack? ReadTrack(ReadOnlySpan<byte> accessUnit, int number)
    {
        var configuration = H264ByteStreamConfiguration.From(accessUnit);
        return H264ByteStreamConfiguration.SizeOf(configuration) is { } size
            ? new(number, MediaTrackKind.Video, MediaCodec.H264, 0, 0, 0, size.Width, size.Height, configuration)
            : null;
    }

    /// <summary>Checks whether an access unit holds an instantaneous decoding refresh slice, from which decoding can start.</summary>
    /// <param name="accessUnit">The access unit, written with start codes.</param>
    /// <returns>Whether a slice of the access unit is an instantaneous decoder refresh slice.</returns>
    internal static bool HasInstantaneousDecoderRefreshSlice(ReadOnlySpan<byte> accessUnit)
    {
        var position = 0;
        while (NetworkAbstractionLayerUnits.TryNextInByteStream(accessUnit, ref position, out var networkAbstractionLayer))
        {
            if (H264NetworkAbstractionLayer.TypeOf(accessUnit[networkAbstractionLayer.Offset]) == H264NetworkAbstractionLayer.InstantaneousDecodingRefreshSlice)
            {
                return true;
            }
        }

        return false;
    }
}
