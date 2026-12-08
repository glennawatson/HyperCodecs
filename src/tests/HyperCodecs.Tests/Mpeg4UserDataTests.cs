// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using HyperCodecs.Video.Mpeg4;

namespace HyperCodecs.Tests;

/// <summary>Tests <see cref="Mpeg4UserData"/>.</summary>
public sealed class Mpeg4UserDataTests
{
    /// <summary>The number of bytes of padding after the identification of the long user data.</summary>
    private const int Padding = 600;

    /// <summary>Checks that DivX identifications are told apart by their packed marker.</summary>
    /// <param name="text">The user data text.</param>
    /// <param name="expected">The expected result, or <see langword="null"/> for data that is not a DivX identification.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("DivX501Build481p", true)]
    [Arguments("DivX501b481p", true)]
    [Arguments("DivX501b481p\0extra", true)]
    [Arguments("DivX501Build481", false)]
    [Arguments("DivX501b481", false)]
    [Arguments("DivX501b481x", false)]
    [Arguments("DivX", null)]
    [Arguments("DivXabc", null)]
    [Arguments("DivX/01", null)]
    [Arguments("DivX501", null)]
    [Arguments("DivX501x481p", null)]
    [Arguments("DivX501Buildp", null)]
    [Arguments("DivX501bp", null)]
    [Arguments("XviD0050", null)]
    [Arguments("", null)]
    public async Task IsDivxPacked_Text_TellsPackedStreamsApart(string text, bool? expected) =>
        await Assert.That(Mpeg4UserData.IsDivxPacked(Encoding.ASCII.GetBytes(text))).IsEqualTo(expected);

    /// <summary>Checks that only the first bytes of long user data are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task IsDivxPacked_LongData_ReadsOnlyTheFirstBytes()
    {
        var data = Encoding.ASCII.GetBytes($"DivX501b481p{new string('x', Padding)}");

        await Assert.That(Mpeg4UserData.IsDivxPacked(data)).IsTrue();
    }
}
