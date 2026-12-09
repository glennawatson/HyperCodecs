// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the value range and buffer checks of the XBM decoder.</summary>
public sealed class XbmDecodeLimitTests
{
    /// <summary>Rejects initializers that do not fit a byte unit.</summary>
    /// <param name="value">The initializer text.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("-129")]
    [Arguments("256")]
    public async Task Decode_ValueOutsideUnit_Throws(string value, CancellationToken cancellationToken)
    {
        var source = Encoding.ASCII.GetBytes($"#define a_width 1\n#define a_height 1\nstatic char a_bits[] = {{ {value} }};");
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(() => XbmImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an output buffer that overlaps the input.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OverlappingOutput_Throws(CancellationToken cancellationToken)
    {
        var buffer = "#define a_width 1\n#define a_height 1\nstatic char a_bits[] = { 0x01 };"u8.ToArray();
        await Assert.That(() => XbmImages.Decode(buffer, buffer, cancellationToken)).Throws<ArgumentException>();
    }
}
