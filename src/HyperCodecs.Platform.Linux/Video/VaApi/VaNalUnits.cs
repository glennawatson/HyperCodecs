// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Platform.Video.VaApi;

/// <summary>The NAL unit types and header sizes the VA-API decoders read, from H.264 clause 7.4.1 and H.265 clause 7.4.2.2.</summary>
internal static class VaNalUnits
{
    /// <summary>The H.264 type of a coded slice of a picture that is not an IDR picture.</summary>
    internal const int H264Slice = 1;

    /// <summary>The H.264 type of a coded slice of an IDR picture.</summary>
    internal const int H264InstantaneousDecodingRefreshSlice = 5;

    /// <summary>The H.264 type of a sequence parameter set.</summary>
    internal const int H264SequenceParameterSet = 7;

    /// <summary>The H.264 type of a picture parameter set.</summary>
    internal const int H264PictureParameterSet = 8;

    /// <summary>The bytes of an H.265 NAL unit header.</summary>
    internal const int H265HeaderBytes = 2;

    /// <summary>The H.265 slice_type of a slice that uses only intra prediction (Table 7-7).</summary>
    internal const int H265IntraSlice = 2;

    /// <summary>The first H.265 type of an intra random access point picture: BLA_W_LP.</summary>
    private const int FirstIntraRandomAccessPoint = 16;

    /// <summary>The last H.265 type of an intra random access point picture, including the reserved ones.</summary>
    private const int LastIntraRandomAccessPoint = 23;

    /// <summary>The H.265 type IDR_W_RADL.</summary>
    private const int H265InstantaneousDecodingRefreshWithLeadingPictures = 19;

    /// <summary>The H.265 type IDR_N_LP.</summary>
    private const int H265InstantaneousDecodingRefreshNoLeadingPictures = 20;

    /// <summary>The bits of the type in the H.264 header byte.</summary>
    private const int H264TypeMask = 0x1F;

    /// <summary>Reads the type from an H.264 NAL unit header byte.</summary>
    /// <param name="header">The header byte.</param>
    /// <returns>The NAL unit type.</returns>
    internal static int H264TypeOf(byte header) => header & H264TypeMask;

    /// <summary>Tells whether an H.265 type is that of an intra random access point picture.</summary>
    /// <param name="type">The NAL unit type.</param>
    /// <returns><see langword="true"/> for types 16 to 23.</returns>
    internal static bool IsH265IntraRandomAccessPoint(int type) => type is >= FirstIntraRandomAccessPoint and <= LastIntraRandomAccessPoint;

    /// <summary>Tells whether an H.265 type is that of an instantaneous decoding refresh picture.</summary>
    /// <param name="type">The NAL unit type.</param>
    /// <returns><see langword="true"/> for IDR_W_RADL and IDR_N_LP.</returns>
    internal static bool IsH265InstantaneousDecodingRefresh(int type) =>
        type is H265InstantaneousDecodingRefreshWithLeadingPictures or H265InstantaneousDecodingRefreshNoLeadingPictures;
}
