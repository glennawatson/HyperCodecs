// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using static HyperCodecs.Tests.Eps.EpsTestFile;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks how artwork is read, balanced and refused.</summary>
public sealed class EpsArtworkTests
{
    /// <summary>The side of the canvas.</summary>
    private const int Side = 4;

    /// <summary>Clears the output when the bounding box has no area.</summary>
    /// <param name="width">The bounding box width.</param>
    /// <param name="height">The bounding box height.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 4)]
    [Arguments(4, 0)]
    public async Task Render_BoundingBoxWithoutArea_ClearsTheOutput(int width, int height, CancellationToken cancellationToken)
    {
        var source = Artwork(width, height, "0 0 4 4 rectfill");
        var size = new ImageSize(Side, Side);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        Array.Fill(output, byte.MaxValue);

        EpsImages.Render(source, size, output, cancellationToken);

        await Assert.That(Painted(output)).IsEqualTo(0);
    }

    /// <summary>Refuses operands or saved states that are left over at the end.</summary>
    /// <param name="command">The unbalanced command.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("1 2")]
    [Arguments("gsave")]
    [Arguments("gsave gsave grestore")]
    public async Task Render_LeftoverState_ThrowsInvalidData(string command, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, command);

        await Assert.That(() => Render(source, Side, Side, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts a balanced save and restore.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_BalancedSaveAndRestore_Succeeds(CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, "gsave grestore", "gsave gsave grestore grestore");

        await Assert.That(Painted(Render(source, Side, Side, cancellationToken))).IsEqualTo(0);
    }

    /// <summary>Refuses nested documents and opaque data in the artwork.</summary>
    /// <param name="begin">The begin comment.</param>
    /// <param name="end">The matching end comment.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("%%BeginDocument: inner.eps", "%%EndDocument")]
    [Arguments("%%BeginFile: inner.ps", "%%EndFile")]
    [Arguments("%%BeginBinary: 0", "%%EndBinary")]
    [Arguments("%%BeginData: 0", "%%EndData")]
    public async Task Render_NestedProgram_ThrowsNotSupported(string begin, string end, CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, begin, end);

        await Assert.That(() => Render(source, Side, Side, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Stops at the end marker even when trailing spaces follow it.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_EndMarkerWithTrailingSpace_IgnoresTheRest(CancellationToken cancellationToken)
    {
        var source = Text(Header, "%%BoundingBox: 0 0 4 4", "%%EndComments", "%%EOF \t", "unknown");

        await Assert.That(Painted(Render(source, Side, Side, cancellationToken))).IsEqualTo(0);
    }

    /// <summary>Reads commands separated by comments and tabs.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_CommentsBetweenCommands_AreSkipped(CancellationToken cancellationToken)
    {
        var source = Artwork(Side, Side, "% a comment", "1 0 0 setrgbcolor\t% another", "0 0 4 4 rectfill");

        await Assert.That(At(Render(source, Side, Side, cancellationToken), Side, 1, 1)).IsEqualTo(Red);
    }
}
