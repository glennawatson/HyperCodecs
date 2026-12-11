// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged JPEG XL files are decoded or rejected with the documented exceptions only.</summary>
public sealed class JpegXlFuzzTests
{
    /// <summary>Checks that files with bytes changed and their ends cut off decode or are rejected.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Decode_DamagedFile_DecodesOrThrowsDocumentedException(CancellationToken cancellationToken) => JpegFamilyFixtureChecks.CheckFilesAsync("jxl-modular-*.jxl", cancellationToken);
}
