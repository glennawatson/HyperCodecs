// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Text;
using HyperCodecs.Images;
using HyperCodecs.Images.Xpm;

namespace HyperCodecs.Tests;

/// <summary>Checks XPM text structure, colour specifications and palette handling at their boundaries.</summary>
public sealed class XpmStructureTests
{
    /// <summary>The size of the output buffer used by the decode tests.</summary>
    private const int OutputBytes = 0x100;

    /// <summary>The start of a C-array XPM with a one-pixel, one-colour values record.</summary>
    private const string OnePixelHead = "/* XPM */\nstatic char *a[] = {\n\"1 1 1 1\",\n";

    /// <summary>The red channel byte that the one-pixel samples use.</summary>
    private const byte Red = 0xFF;

    /// <summary>The number of letters in a colour name too long for the lookup buffer.</summary>
    private const int LongNameLength = 0x28;

    /// <summary>Rejects XPM text that is malformed.</summary>
    /// <param name="text">The XPM text.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("/* XPM */\nstatic char *a[]")]
    [Arguments("/* XPM */\nstatic char *a[] ; {")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 1 1\n")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 1 1")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 1 1\\")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n/* never closed\n")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 1 1\" \"a c red\"\n")]
    [Arguments("<h>\"a c red\\q\",\n\"a\"\n};")]
    [Arguments("<h>\"a c red\",\n\"a\"\n")]
    [Arguments("<h>\"a c red\",\n\"a\"\n}")]
    [Arguments("<h>\"a c red\",\n\"b\"\n};")]
    [Arguments("<h>\"a x red\",\n\"a\"\n};")]
    [Arguments("<h>\"a s symbolic\",\n\"a\"\n};")]
    [Arguments("<h>\"a c #12\",\n\"a\"\n};")]
    [Arguments("<h>\"a c red x\",\n\"a\"\n};")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 0 1\",\n\"a\"\n};")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 1 0\",\n\"a c red\",\n\"a\"\n};")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1000 1000 1 1\",\n\"a c red\",\n\"a\"\n};")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 1 1 0 0 0\",\n\"a c red\",\n\"a\"\n};")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 1 1 abc\",\n\"a c red\",\n\"a\"\n};")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 1 1 0\",\n\"a c red\",\n\"a\"\n};")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 2 2\",\n\"aa c red\",\n\"aa c blue\",\n\"aa\"\n};")]
    [Arguments("! XPM2\n1 1 1 1\n")]
    [Arguments("! XPM2\n1 1 1 1 XPMEXT\na c red\na\nNOTEXT info\nXPMENDEXT\n")]
    [Arguments("! XPM2\n1 1 1 1 XPMEXT\na c red\na\nXPMEXT\nXPMENDEXT\n")]
    [Arguments("! XPM2\n1 1 1 1\na c red\n")]
    public async Task Decode_MalformedText_Throws(string text, CancellationToken cancellationToken)
    {
        var source = Encoding.Latin1.GetBytes(text.Replace("<h>", OnePixelHead, StringComparison.Ordinal));
        var output = new byte[OutputBytes];
        await Assert.That(() => ImageDecoders.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Decodes valid XPM text that uses varied colour notations, escapes and line endings.</summary>
    /// <param name="text">The XPM text.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<h>\"a c #FFF\",\n\"a\"\n};")]
    [Arguments("<h>\"a c #FFFFFF\",\n\"a\"\n};")]
    [Arguments("<h>\"a c #FFFFFFFFF\",\n\"a\"\n};")]
    [Arguments("<h>\"a c #FFFFFFFFFFFF\",\n\"a\"\n};")]
    [Arguments("<h>\"a c #GGG g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c #FFFFFFFFFFFFF g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c rgb:FF/00/00\",\n\"a\"\n};")]
    [Arguments("<h>\"a c rgb:F/0/0\",\n\"a\"\n};")]
    [Arguments("<h>\"a c rgb:ff/00 g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c rgb:zz/0/0 g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c rgb:ffff g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c rgb:0/zz/0 g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c rgb:0/0/zz g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c rgb:FFFFF/0/0 g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c #0G0G0G g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c #00GG00 g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c none\",\n\"a\"\n};")]
    [Arguments("<h>\"a c red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c Light Sea Green\",\n\"a\"\n};")]
    [Arguments("<h>\"a c Dark\tSlate Gray\",\n\"a\"\n};")]
    [Arguments("<h>\"a c red! g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c light x g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a s name c red m black g gray g4 gray\",\n\"a\"\n};")]
    [Arguments("<h>\"a m black c #12 g red\",\n\"a\"\n};")]
    [Arguments("<h>\"a c   red   \",\n\"a\"\n};")]
    [Arguments("ï»¿/* XPM */\nstatic char *a[] = {\n\"1 1 1 1\",\n\"a c red\",\n\"a\"\n};")]
    [Arguments("/* XPM */\n// a comment\nstatic char *a[] = {\n/* another */\n\"1 1 1 1\", // trailing\n\"a c red\",\n\"a\"\n// last\n};")]
    [Arguments("/* XPM */\nstatic char *a[] = {\n\"1 1 1 1\",\n\"a c red s \\\\ \\\" \\t \\?\",\n\"a\"\n};")]
    [Arguments("! XPM2\n1 1 1 1\na c red\na")]
    [Arguments("! XPM2 natural\r\n! comment\r\n1 1 1 1\r\na c red\r\na\r\n")]
    [Arguments("! XPM2\r1 1 1 1\ra c red\ra\r")]
    [Arguments("  ! XPM2 natural\n1 1 1 1 XPMEXT\na c red\na\nXPMEXT info\ndata\nXPMENDEXT\n")]
    [Arguments("! XPM2\n1 1 1 1 XPMEXT\na c red\na\nXPMEXT info\n  XPMENDEXT  \n")]
    [Arguments("! XPM2\n1 1 1 1 3 4\na c red\na\n")]
    [Arguments("! XPM2\n1 1 1 1 3 4 XPMEXT\na c red\na\nXPMEXT info\nXPMENDEXT\n")]
    public async Task Decode_ValidText_Succeeds(string text, CancellationToken cancellationToken)
    {
        var source = Encoding.Latin1.GetBytes(text.Replace("<h>", OnePixelHead, StringComparison.Ordinal));
        var output = new byte[OutputBytes];
        var size = ImageDecoders.Decode(source, output, cancellationToken);
        await Assert.That(size).IsEqualTo(new(1, 1));
    }

    /// <summary>Falls back to another visual when a colour name is longer than the lookup buffer.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_OverlongColorName_UsesLaterVisual(CancellationToken cancellationToken)
    {
        var source = Encoding.Latin1.GetBytes($"{OnePixelHead}\"a c {new string('a', LongNameLength)} g red\",\n\"a\"\n}};");
        var output = new byte[OutputBytes];
        _ = ImageDecoders.Decode(source, output, cancellationToken);
        await Assert.That(output[0]).IsEqualTo(Red);
    }

    /// <summary>Rejects text that has no XPM signature or an unsupported plain-text dialect.</summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("garbage")]
    [Arguments("! XPM2 other\n1 1 1 1\n")]
    public async Task Open_MissingSignature_Throws(string text, CancellationToken cancellationToken)
    {
        var source = Encoding.Latin1.GetBytes(text);
        await Assert.That(() => Open(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Recognises only the supported XPM signatures.</summary>
    /// <param name="text">The text.</param>
    /// <param name="expected">Whether the text matches.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("/* XPM */", true)]
    [Arguments("/* XPM2 C */", true)]
    [Arguments("! XPM2", true)]
    [Arguments("! XPM3", false)]
    [Arguments("# XPM2", false)]
    [Arguments("! XPM2 natural", true)]
    [Arguments("! XPM2 natural extra", false)]
    [Arguments("! XPM2 other", false)]
    [Arguments("! XPM3", false)]
    [Arguments("!", false)]
    [Arguments("# XPM", false)]
    public async Task Matches_Signature_ReturnsExpected(string text, bool expected)
    {
        var source = Encoding.Latin1.GetBytes(text);
        await Assert.That(XpmText.Matches(source)).IsEqualTo(expected);
    }

    /// <summary>Rejects a bitmap with a semi-transparent first pixel and encodes repeated adjacent pixels.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_SemiTransparentFirstPixel_Throws(CancellationToken cancellationToken)
    {
        byte[] pixels = [0x10, 0x20, 0x30, 0x80];
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => XpmEncoder.Encode(pixels, new(1, 1), writer, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Encodes a row where neighbouring pixels repeat so that the repeats are skipped.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_RepeatedNeighbours_RoundTrips(CancellationToken cancellationToken)
    {
        byte[] pixels = [0xFF, 0, 0, 0xFF, 0, 0, 0xFF, 0xFF, 0, 0, 0xFF, 0xFF, 0, 0, 0xFF, 0xFF, 0, 0xFF, 0, 0xFF];
        var writer = new ArrayBufferWriter<byte>();
        XpmEncoder.Encode(pixels, new(0x05, 1), writer, cancellationToken);
        var output = new byte[pixels.Length];
        _ = ImageDecoders.Decode(writer.WrittenMemory, output, cancellationToken);
        await Assert.That(output.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>Compares symbols through the memory and span forms of the comparer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SymbolComparer_MemoryForms_MatchSpanForms()
    {
        ReadOnlyMemory<byte> first = "ab"u8.ToArray();
        ReadOnlyMemory<byte> same = "ab"u8.ToArray();
        ReadOnlyMemory<byte> other = "ac"u8.ToArray();
        var comparer = XpmSymbolComparer.Instance;
        await Assert.That(comparer.Equals(first, same)).IsTrue();
        await Assert.That(comparer.Equals(first, other)).IsFalse();
        await Assert.That(comparer.GetHashCode(first)).IsEqualTo(comparer.GetHashCode(same));
    }

    /// <summary>Releases the rented table when growing it is cancelled.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ColorMap_CancelledWhileGrowing_Throws() =>
        await Assert.That(GrowCancelled).Throws<OperationCanceledException>();

    /// <summary>Opens the text, which throws when the signature is missing.</summary>
    /// <param name="source">The text bytes.</param>
    /// <param name="cancellationToken">Cancels scanning.</param>
    private static void Open(byte[] source, CancellationToken cancellationToken)
    {
        var text = new XpmText(source, cancellationToken);
        text.Dispose();
    }

    /// <summary>Fills the initial colour table and then adds one more colour with a cancelled token.</summary>
    private static void GrowCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        Span<uint> storage = stackalloc uint[XpmColorMap.InitialCapacity * XpmColorMap.WordsPerColor];
        var map = new XpmColorMap(storage);
        try
        {
            for (uint color = 1; color <= XpmColorMap.InitialCapacity; color++)
            {
                map.Add(color, cancellation.Token);
            }

            cancellation.Cancel();
            map.Add(uint.MaxValue, cancellation.Token);
        }
        finally
        {
            map.Dispose();
        }
    }
}
