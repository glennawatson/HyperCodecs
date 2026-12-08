// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Describes bytes to overwrite in a synthetic JPEG XS codestream.</summary>
/// <param name="Name">The case name shown in the test report.</param>
/// <param name="Options">The stream to build before the overwrite.</param>
/// <param name="Offset">The byte offset of the overwrite.</param>
/// <param name="Replacement">The replacement bytes.</param>
public sealed record JpegXsCorruption(string Name, JpegXsTestOptions Options, int Offset, byte[] Replacement)
{
    /// <summary>Builds the stream and applies the overwrite.</summary>
    /// <returns>The corrupted codestream.</returns>
    public byte[] Apply()
    {
        var bytes = JpegXsTestStream.Build(Options);
        Replacement.CopyTo(bytes, Offset);
        return bytes;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
