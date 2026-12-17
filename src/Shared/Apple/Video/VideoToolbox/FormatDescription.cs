// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs;

namespace HyperCodecs.Platform.Video.VideoToolbox;

/// <summary>Makes the CoreMedia format description that tells VideoToolbox how a track's pictures are coded, from the parameter sets in the track's configuration record.</summary>
internal static unsafe class FormatDescription
{
    /// <summary>Makes the description of a track.</summary>
    /// <param name="track">The H.264 or H.265 track.</param>
    /// <param name="failure">Receives why no description was made, when none was.</param>
    /// <returns>The description, or <see langword="null"/> when the configuration holds no usable parameter sets or CoreMedia refused them.</returns>
    internal static CoreFoundationHandle? Create(MediaTrack track, out DecoderFailure failure)
    {
        ArgumentNullException.ThrowIfNull(track);
        var lengthSize = AnnexB.LengthSize(track.Codec, track.Configuration.Span);
        var stream = new ArrayBufferWriter<byte>();
        if (lengthSize == 0 || !AnnexB.WriteParameterSets(track.Codec, track.Configuration.Span, stream))
        {
            failure = new("The track has no parameter sets", 0);
            return null;
        }

        var units = new List<Range>();
        AnnexB.ListUnits(stream.WrittenSpan, units);
        var sets = new nint[units.Count];
        var sizes = new nint[units.Count];
        fixed (byte* bytes = stream.WrittenSpan)
        {
            for (var unitIndex = 0; unitIndex < units.Count; unitIndex++)
            {
                var start = units[unitIndex].Start.Value;
                sets[unitIndex] = (nint)(bytes + start);
                sizes[unitIndex] = units[unitIndex].End.Value - start;
            }

            return CreateFrom(track.Codec, sets, sizes, lengthSize, out failure);
        }
    }

    /// <summary>Asks CoreMedia for the description.</summary>
    /// <param name="codec">The coding.</param>
    /// <param name="sets">The start of each parameter set.</param>
    /// <param name="sizes">The length of each parameter set.</param>
    /// <param name="lengthSize">The bytes of each NAL unit's length in the pictures.</param>
    /// <param name="failure">Receives why no description was made, when none was.</param>
    /// <returns>The description, or <see langword="null"/>.</returns>
    private static CoreFoundationHandle? CreateFrom(MediaCodec codec, nint[] sets, nint[] sizes, int lengthSize, out DecoderFailure failure)
    {
        void* description;
        int status;
        fixed (nint* setPointers = sets.AsSpan())
        {
            fixed (nint* sizePointers = sizes.AsSpan())
            {
                status = codec == MediaCodec.H265
                    ? NativeMethods.CoreMediaVideoFormatDescriptionCreateFromHEVCParameterSets(null, sets.Length, (byte**)setPointers, sizePointers, lengthSize, null, &description)
                    : NativeMethods.CoreMediaVideoFormatDescriptionCreateFromH264ParameterSets(null, sets.Length, (byte**)setPointers, sizePointers, lengthSize, &description);
            }
        }

        if (status != 0)
        {
            failure = new("CoreMedia did not accept the parameter sets", status);
            return null;
        }

        failure = default;
        return new(description);
    }
}
