// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the XBM metadata directives and pixel array declaration.</summary>
public sealed class XbmHeaderTests
{
    /// <summary>The bytes of the one-pixel output.</summary>
    private const int PixelBytes = ImageSize.PixelBytes;

    /// <summary>Accepts an identifier stem that starts with an underscore.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetInformation_UnderscoreStem_Succeeds(CancellationToken cancellationToken)
    {
        var source = "#define _a_width 1\n#define _a_height 1\nstatic char _a_bits[] = { 0x01 };"u8.ToArray();
        await Assert.That(XbmImages.GetInformation(source, cancellationToken).Size).IsEqualTo(new(1, 1));
    }

    /// <summary>Rejects declarations whose identifier does not start like a C identifier, or a pixel array with an unsupported type.</summary>
    /// <param name="text">The XBM source text.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("#define 1a_width 1\n#define 1a_height 1\nstatic char 1a_bits[] = { 0x01 };")]
    [Arguments("#define a_width 1\n#define a_height 1\nstatic int a_bits[] = { 0x01 };")]
    [Arguments("#define a_width 1\n#define a_height 1\nstatic char a_bits[] = { // unfinished")]
    [Arguments("#define a_width 1\n#define a_height 1\nstatic char a_data[] = { 0x01 };")]
    [Arguments("#define a_width 1\n#define a_height 1\nstatic char a_bits ] = { 0x01 };")]
    [Arguments("#define a_width 1\n#define a_height 1\nstatic char a_bits[ = { 0x01 };")]
    [Arguments("#define a_width 1\n#define a_height 1\nstatic char a_bits[] { 0x01 };")]
    [Arguments("#define a_width 1\n#define a_height 1\nstatic char a_bits[] = 0x01 };")]
    [Arguments("#define a_width 1\n#define a_height 1\nstatic char b_bits[] = { 0x01 };")]
    public async Task Decode_InvalidDeclaration_Throws(string text, CancellationToken cancellationToken)
    {
        var source = System.Text.Encoding.ASCII.GetBytes(text);
        var output = new byte[PixelBytes];
        await Assert.That(() => XbmImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }
}
