// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the HTJ2K capability marker, wrapper and segment validation on crafted bytes.</summary>
public sealed class Jpeg2000HighThroughputCodingTests
{
    /// <summary>The SIZ capability bit that declares extended capabilities.</summary>
    private const ushort ExtendedCapability = 0x4000;

    /// <summary>The CAP flag that declares different block coding per tile-component.</summary>
    private const ushort DeclaredFlag = 0x8000;

    /// <summary>The block style bits for the mixed high throughput style.</summary>
    private const byte MixedOptions = 0xC0;

    /// <summary>The position of Rsiz in a codestream.</summary>
    private const int CapabilitiesOffset = 0x06;

    /// <summary>The length of a minimal SOC, SIZ prefix.</summary>
    private const int PrefixLength = 0x08;

    /// <summary>Rejects capability markers that are repeated, short, odd, sized wrongly or use reserved bits.</summary>
    /// <param name="payload">The hexadecimal CAP payload.</param>
    /// <param name="repeated">Whether a capability word was already signalled.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("000200000000", true)]
    [Arguments("0002", false)]
    [Arguments("0002000000", false)]
    [Arguments("0002000000000000", false)]
    [Arguments("000200000040", false)]
    [Arguments("000200004000", false)]
    public async Task Read_InvalidCapability_Throws(string payload, bool repeated)
    {
        var data = Convert.FromHexString(payload);

        await Assert.That(() => Jpeg2000HighThroughputCoding.Read(data, repeated ? (ushort)0 : null)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a capability marker that declares something other than Part 15.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_OtherCapability_Throws()
    {
        var data = Convert.FromHexString("000100000000");

        await Assert.That(() => Jpeg2000HighThroughputCoding.Read(data, null)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a mixed block style when the capability marker does not allow it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Apply_MixedStyleWithoutMixedCapability_Throws()
    {
        var source = new byte[PrefixLength];
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(CapabilitiesOffset), ExtendedCapability);
        var coding = default(Jpeg2000HeaderCoding) with { BlockOptions = MixedOptions };

        await Assert.That(() => Jpeg2000HighThroughputCoding.Apply(source, DeclaredFlag, coding)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects wrapped codestreams that are short, unmarked or not extended.</summary>
    /// <param name="length">The number of bytes to supply.</param>
    /// <param name="signature">Whether to start with the SOC and SIZ markers.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x07, true)]
    [Arguments(PrefixLength, false)]
    [Arguments(PrefixLength, true)]
    public async Task ValidateWrappedCodestream_NotExtended_Throws(int length, bool signature)
    {
        var data = new byte[length];
        if (signature)
        {
            Jpeg2000Image.CodestreamSignature.CopyTo(data);
        }

        await Assert.That(() => Jpeg2000HighThroughputCoding.ValidateWrappedCodestream(data)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects marker emulation inside an HT segment.</summary>
    /// <param name="segment">The hexadecimal segment bytes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FF")]
    [Arguments("01FF90")]
    public async Task ValidateSegment_MarkerEmulation_Throws(string segment)
    {
        var data = Convert.FromHexString(segment);

        await Assert.That(() => Jpeg2000HighThroughputCoding.ValidateSegment(data)).Throws<InvalidDataException>();
    }
}
