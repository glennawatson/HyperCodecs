// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that the JBIG1 image header is validated field by field.</summary>
public sealed class JbigHeaderTests
{
    /// <summary>The length of the fixed header.</summary>
    private const int HeaderBytes = 20;

    /// <summary>The offset of the option byte.</summary>
    private const int OptionsOffset = 19;

    /// <summary>The option bits that announce a private table in the header.</summary>
    private const byte PrivateTable = 0x06;

    /// <summary>The length of the private table.</summary>
    private const int PrivateTableBytes = 1728;

    /// <summary>The marker that ends a stripe.</summary>
    private const byte StripeEnd = 0x02;

    /// <summary>Checks that one invalid header byte is refused.</summary>
    /// <param name="offset">The header byte to change.</param>
    /// <param name="value">The new value of the byte.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, (byte)1)]
    [Arguments(2, (byte)0)]
    [Arguments(3, (byte)1)]
    [Arguments(7, (byte)0)]
    [Arguments(11, (byte)0)]
    [Arguments(15, (byte)0)]
    [Arguments(16, (byte)0x80)]
    [Arguments(18, (byte)0x01)]
    [Arguments(18, (byte)0x07)]
    [Arguments(18, (byte)0x10)]
    [Arguments(19, (byte)0x80)]
    [Arguments(4, (byte)0x80)]
    [Arguments(8, (byte)0x80)]
    public async Task GetSize_InvalidHeaderByte_ThrowsInvalidData(int offset, byte value, CancellationToken cancellationToken)
    {
        var encoded = Make(offset, value);
        await Assert.That(() => JbigImages.GetSize(encoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a stream that needs another layer or plane is reported as unsupported.</summary>
    /// <param name="offset">The header byte to change.</param>
    /// <param name="value">The new value of the byte.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, (byte)1)]
    [Arguments(2, (byte)2)]
    public async Task GetSize_ExtraLayerOrPlane_ThrowsNotSupported(int offset, byte value, CancellationToken cancellationToken)
    {
        var encoded = Make(offset, value);
        await Assert.That(() => JbigImages.GetSize(encoded, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a header cut short is refused.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_TruncatedHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var encoded = Make(0, 0);
        await Assert.That(() => JbigImages.GetSize(encoded.AsSpan(0, HeaderBytes - 1), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a private table that is announced but not present is refused, and that a present one is skipped.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_PrivateTable_RequiresTheTableBytes(CancellationToken cancellationToken)
    {
        var missingTable = Make(OptionsOffset, PrivateTable);
        var padded = new byte[HeaderBytes + PrivateTableBytes];
        missingTable.AsSpan(0, HeaderBytes).CopyTo(padded);
        padded[OptionsOffset] = PrivateTable;
        byte[] complete = [.. padded, 0xff, StripeEnd];
        await Assert.That(() => JbigImages.GetSize(missingTable.AsSpan(0, HeaderBytes), cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(JbigImages.GetSize(complete, cancellationToken)).IsEqualTo(new(1, 1));
    }

    /// <summary>Makes the header of a one-pixel image and changes one byte.</summary>
    /// <param name="offset">The header byte to change.</param>
    /// <param name="value">The new value of the byte.</param>
    /// <returns>The stream.</returns>
    private static byte[] Make(int offset, byte value)
    {
        byte[] encoded = [0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0xff, StripeEnd];
        encoded[offset] = value;
        return encoded;
    }
}
