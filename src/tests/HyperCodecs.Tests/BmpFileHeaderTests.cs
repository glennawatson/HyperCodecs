// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Tests;

/// <summary>Checks the checks that the BMP file header makes before the pixel offset is trusted.</summary>
public sealed class BmpFileHeaderTests
{
    /// <summary>Rejects input that is shorter than a file header or lacks the signature.</summary>
    /// <param name="length">The length of the input.</param>
    /// <param name="signature">Whether the input starts with the signature.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x0D, true)]
    [Arguments(0x20, false)]
    public async Task Read_ShortOrUnsignedInput_Throws(int length, bool signature, CancellationToken cancellationToken)
    {
        var source = new byte[length];
        if (signature)
        {
            "BM"u8.CopyTo(source);
        }

        await Assert.That(() => BmpFileHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }
}
