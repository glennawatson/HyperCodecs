// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Wraps payloads into H.264 NAL units.</summary>
internal static class H264TestNetworkAbstractionLayer
{
    /// <summary>The NAL unit type of a slice that is not an IDR slice.</summary>
    internal const int SliceType = 1;

    /// <summary>The NAL unit type of the first partition of a partitioned slice.</summary>
    internal const int PartitionAType = 2;

    /// <summary>The NAL unit type of the second partition of a partitioned slice.</summary>
    internal const int PartitionBType = 3;

    /// <summary>The NAL unit type of the third partition of a partitioned slice.</summary>
    internal const int PartitionCType = 4;

    /// <summary>The NAL unit type of an IDR slice.</summary>
    internal const int InstantaneousDecodingRefreshSliceType = 5;

    /// <summary>The NAL unit type of a sequence parameter set.</summary>
    internal const int SequenceParameterSetType = 7;

    /// <summary>The NAL unit type of a picture parameter set.</summary>
    internal const int PictureParameterSetType = 8;

    /// <summary>The zero bytes in a row that make a following small byte need an emulation prevention byte.</summary>
    private const int EmulationZeros = 2;

    /// <summary>The bit position of the reference indicator in the NAL header.</summary>
    private const int ReferenceShift = 5;

    /// <summary>The largest byte that needs an emulation prevention byte in front of it after two zero bytes.</summary>
    private const byte EmulationLimit = 3;

    /// <summary>The emulation prevention byte.</summary>
    private const byte Prevention = 3;

    /// <summary>Makes a NAL unit, with its header and the emulation prevention bytes the payload needs.</summary>
    /// <param name="referenceIndicator">The nal_ref_idc.</param>
    /// <param name="type">The nal_unit_type.</param>
    /// <param name="payload">The payload that follows the header.</param>
    /// <returns>The NAL unit without a start code or length.</returns>
    internal static byte[] Wrap(int referenceIndicator, int type, byte[] payload)
    {
        var unit = new List<byte> { (byte)((referenceIndicator << ReferenceShift) | type) };
        var zeros = 0;
        foreach (var value in payload)
        {
            if (zeros >= EmulationZeros && value <= EmulationLimit)
            {
                unit.Add(Prevention);
                zeros = 0;
            }

            unit.Add(value);
            zeros = value == 0 ? zeros + 1 : 0;
        }

        return [.. unit];
    }
}
