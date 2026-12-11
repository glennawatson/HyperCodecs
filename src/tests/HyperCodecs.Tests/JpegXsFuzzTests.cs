// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged JPEG XS streams are decoded or rejected with the documented exceptions only.</summary>
public sealed class JpegXsFuzzTests
{
    /// <summary>Checks that streams with bytes changed and their ends cut off decode or are rejected.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedStream_DecodesOrThrowsDocumentedException()
    {
        List<byte[]> files =
        [
            JpegXsTestStream.Build(new()),
            JpegXsTestStream.Build(new() { Dense = true }),
            JpegXsTestStream.Build(new() { Raw = true }),
            JpegXsTestStream.Build(new() { DeclareLength = true }),
        ];
        await JpegFamilyFixtureChecks.CheckFixturesAsync(files, CancellationToken.None);
    }
}
