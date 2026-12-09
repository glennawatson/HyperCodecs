// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using HyperCodecs.Images.Eps;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks the line and word scanner shared by comments and drawing commands.</summary>
public sealed class EpsTextTests
{
    /// <summary>Ends a line at a line feed, a carriage return or both together.</summary>
    /// <param name="text">The text.</param>
    /// <param name="line">The expected first line.</param>
    /// <param name="rest">The expected text after the line.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("a\nb", "a", "b")]
    [Arguments("a\rb", "a", "b")]
    [Arguments("a\r\nb", "a", "b")]
    [Arguments("a\r", "a", "")]
    [Arguments("a\n\nb", "a", "\nb")]
    [Arguments("a\r\rb", "a", "\rb")]
    [Arguments("a", "a", "")]
    [Arguments("", "", "")]
    public async Task ReadLine_Terminator_SplitsTheText(string text, string line, string rest)
    {
        var bytes = Encoding.ASCII.GetBytes(text);

        var actual = ReadLine(bytes, out var remaining);

        await Assert.That(actual).IsEqualTo(line);
        await Assert.That(remaining).IsEqualTo(rest);
    }

    /// <summary>Checks the signature line for the Adobe name, the EPSF name and numeric versions.</summary>
    /// <param name="line">The first line.</param>
    /// <param name="expected">Whether it is a valid EPS header.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("%!PS-Adobe-3.0 EPSF-3.0", true)]
    [Arguments("%!PS-Adobe-3.0 EPSF-3.0 extra", true)]
    [Arguments("%!PS-Adobe-3.0", false)]
    [Arguments("%!PS-Adobe-3 EPSF-3.0", false)]
    [Arguments("%!PS-Adobe-.0 EPSF-3.0", false)]
    [Arguments("%!PS-Adobe-3. EPSF-3.0", false)]
    [Arguments("%!PS-Adobe-3.x EPSF-3.0", false)]
    [Arguments("%!PS-Adobe-x.0 EPSF-3.0", false)]
    [Arguments("%!PS-Adobe-3.0 EPSF-3", false)]
    [Arguments("%!PS-Adobe-3.0 EPSX-3.0", false)]
    [Arguments("%!PS-Adobe-3.0 EPSF-3.x", false)]
    [Arguments("%!PS-Adobe-3.0 EPSF-x.0", false)]
    [Arguments("%!PS-Adobe-3.0 EPSF-.0", false)]
    [Arguments("%!PS-Adobe-3.0 EPSF-3.", false)]
    [Arguments("%!PX-Adobe-3.0 EPSF-3.0", false)]
    public async Task HasHeader_FirstLine_ChecksTheSignature(string line, bool expected) =>
        await Assert.That(EpsText.HasHeader(Encoding.ASCII.GetBytes(line))).IsEqualTo(expected);

    /// <summary>Reads words, commands and integers without consuming the delimiters.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_WordsCommandsAndIntegers_AdvanceThroughTheText()
    {
        var words = ReadAll("  one two(x) -5 12x"u8.ToArray());

        await Assert.That(words).IsEqualTo("one|two|(|x|)|-5|12x");
    }

    /// <summary>Refuses an integer field that is not a whole number.</summary>
    /// <param name="text">The field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("x")]
    [Arguments("12x")]
    [Arguments("99999999999")]
    public async Task ReadInteger_NotAnInteger_ThrowsInvalidData(string text) =>
        await Assert.That(() => ReadInteger(Encoding.ASCII.GetBytes(text))).Throws<InvalidDataException>();

    /// <summary>Reads one line and reports the rest as text.</summary>
    /// <param name="bytes">The text.</param>
    /// <param name="remaining">The text after the line.</param>
    /// <returns>The first line.</returns>
    private static string ReadLine(byte[] bytes, out string remaining)
    {
        ReadOnlySpan<byte> source = bytes;
        var line = Encoding.ASCII.GetString(EpsText.ReadLine(ref source));
        remaining = Encoding.ASCII.GetString(source);
        return line;
    }

    /// <summary>Reads two words, then commands until the text ends.</summary>
    /// <param name="bytes">The text.</param>
    /// <returns>The tokens joined with bars.</returns>
    private static string ReadAll(byte[] bytes)
    {
        ReadOnlySpan<byte> source = bytes;
        var tokens = new List<string> { Encoding.ASCII.GetString(EpsText.ReadWord(ref source)) };
        source = EpsText.TrimStart(source);
        while (!source.IsEmpty)
        {
            tokens.Add(Encoding.ASCII.GetString(EpsText.ReadCommand(ref source)));
            source = EpsText.TrimStart(source);
        }

        return string.Join('|', tokens);
    }

    /// <summary>Reads one integer field.</summary>
    /// <param name="bytes">The field text.</param>
    /// <returns>The integer.</returns>
    private static int ReadInteger(byte[] bytes)
    {
        ReadOnlySpan<byte> source = bytes;
        return EpsText.ReadInteger(ref source);
    }
}
