// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks that the encoder rejects point transforms that the decoder would refuse.</summary>
public sealed class Jpeg2000NonlinearEncodingValidationTests
{
    /// <summary>The scope selector for the main header.</summary>
    private const int MainHeader = -1;

    /// <summary>Rejects a malformed marker body and a transform that does not fit the component.</summary>
    /// <param name="payload">The hexadecimal marker body.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FFFF0704")]
    [Arguments("FFFF8703")]
    public async Task EncodePackedCodestream_UnusableTransform_ThrowsArgumentException(string payload, CancellationToken token)
    {
        var options = Jpeg2000EncodingOptions.Default with
        {
            NonlinearTransforms = new Jpeg2000NonlinearTransformSegment[] { new(MainHeader, Convert.FromHexString(payload)) },
        };

        var encoded = new ArrayBufferWriter<byte>();
        var action = () => Jpeg2000Encoder.EncodePackedCodestream([0], new(new(1, 1), 1, Jpeg2000SamplePrecision.ByteBits), options, encoded, token);

        await Assert.That(action).Throws<ArgumentException>();
    }
}
