// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds tiny JPEG-LS streams from marker segments, so that a test can break one field of a valid stream.</summary>
internal static class JpegLsTestStream
{
    /// <summary>The marker segment prefix.</summary>
    internal const byte Prefix = 0xFF;

    /// <summary>The start of image marker code.</summary>
    internal const byte StartOfImageCode = 0xD8;

    /// <summary>The end of image marker code.</summary>
    internal const byte EndOfImageCode = 0xD9;

    /// <summary>The JPEG-LS frame marker code.</summary>
    internal const byte FrameCode = 0xF7;

    /// <summary>The scan marker code.</summary>
    internal const byte ScanCode = 0xDA;

    /// <summary>The preset marker code.</summary>
    internal const byte PresetCode = 0xF8;

    /// <summary>The define-number-of-lines marker code.</summary>
    internal const byte DefineHeightCode = 0xDC;

    /// <summary>The restart interval marker code.</summary>
    internal const byte RestartIntervalCode = 0xDD;

    /// <summary>The first application marker code.</summary>
    internal const byte ApplicationCode = 0xE1;

    /// <summary>The marker code that the HP colour transform uses.</summary>
    internal const byte HpApplicationCode = 0xE8;

    /// <summary>The comment marker code.</summary>
    internal const byte CommentCode = 0xFE;

    /// <summary>The preset type for coding parameters.</summary>
    internal const byte CodingParametersType = 1;

    /// <summary>The preset type for extended dimensions.</summary>
    internal const byte OversizeType = 4;

    /// <summary>The coded bytes of a sample with value one.</summary>
    internal const byte SampleOne = 0x50;

    /// <summary>The coded bytes of a sample with value two when it is the second component of a planar frame.</summary>
    internal const byte SampleTwo = 0x70;

    /// <summary>The coded bytes of a sample with value three when it is the third component of a planar frame.</summary>
    internal const byte SampleThree = 0x28;

    /// <summary>The identifier of the first component of an RGB frame.</summary>
    internal const byte Red = 1;

    /// <summary>The identifier of the second component of an RGB frame.</summary>
    internal const byte Green = 2;

    /// <summary>The identifier of the third component of an RGB frame.</summary>
    internal const byte Blue = 3;

    /// <summary>The precision of the test frames.</summary>
    private const byte Precision = 8;

    /// <summary>The sampling factors of a component with no subsampling.</summary>
    private const byte UnitSampling = 0x11;

    /// <summary>Gets the identifiers of the three components in an RGB frame.</summary>
    internal static byte[] RedGreenBlue => [Red, Green, Blue];

    /// <summary>Gets the start of image marker.</summary>
    internal static byte[] StartOfImage => [Prefix, StartOfImageCode];

    /// <summary>Gets the end of image marker.</summary>
    internal static byte[] EndOfImage => [Prefix, EndOfImageCode];

    /// <summary>Joins parts into one stream.</summary>
    /// <param name="parts">The parts in order.</param>
    /// <returns>The stream.</returns>
    internal static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

    /// <summary>Makes a marker segment.</summary>
    /// <param name="code">The marker code.</param>
    /// <param name="payload">The bytes after the length.</param>
    /// <returns>The segment, with its marker and length.</returns>
    internal static byte[] Segment(byte code, params byte[] payload)
    {
        var length = payload.Length + sizeof(ushort);
        return [Prefix, code, (byte)(length >> 8), (byte)length, .. payload];
    }

    /// <summary>Makes a frame header for eight-bit components.</summary>
    /// <param name="height">The number of lines.</param>
    /// <param name="width">The number of samples per line.</param>
    /// <param name="identifiers">The identifier of each component.</param>
    /// <returns>The segment.</returns>
    internal static byte[] Frame(int height, int width, params byte[] identifiers)
    {
        List<byte> payload = [Precision, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, (byte)identifiers.Length];
        foreach (var identifier in identifiers)
        {
            payload.AddRange([identifier, UnitSampling, 0]);
        }

        return Segment(FrameCode, [.. payload]);
    }

    /// <summary>Makes a scan header.</summary>
    /// <param name="near">The allowed error.</param>
    /// <param name="interleave">The interleave mode.</param>
    /// <param name="pointTransform">The point transform.</param>
    /// <param name="identifiers">The identifier of each component in the scan.</param>
    /// <returns>The segment.</returns>
    internal static byte[] Scan(byte near, byte interleave, byte pointTransform, params byte[] identifiers)
    {
        List<byte> payload = [(byte)identifiers.Length];
        foreach (var identifier in identifiers)
        {
            payload.AddRange([identifier, 0]);
        }

        payload.AddRange([near, interleave, pointTransform]);
        return Segment(ScanCode, [.. payload]);
    }

    /// <summary>Makes a header for a scan of one component without a point transform or error.</summary>
    /// <param name="identifier">The identifier of the component.</param>
    /// <returns>The segment.</returns>
    internal static byte[] SingleScan(byte identifier) => Scan(0, 0, 0, identifier);

    /// <summary>Makes an extended dimensions segment.</summary>
    /// <param name="height">The bytes of the height.</param>
    /// <param name="width">The bytes of the width.</param>
    /// <returns>The segment, whose field width is the length of the height.</returns>
    internal static byte[] Oversize(byte[] height, byte[] width) => Segment(PresetCode, [OversizeType, (byte)height.Length, .. height, .. width]);

    /// <summary>Makes a stream of one grey component whose scan carries the sample one.</summary>
    /// <param name="height">The frame height.</param>
    /// <param name="width">The frame width.</param>
    /// <param name="between">The segments between the frame header and the scan header.</param>
    /// <returns>The stream.</returns>
    internal static byte[] Grey(int height, int width, params byte[][] between) =>
        Join(StartOfImage, Frame(height, width, 1), Join(between), SingleScan(1), [SampleOne], EndOfImage);
}
