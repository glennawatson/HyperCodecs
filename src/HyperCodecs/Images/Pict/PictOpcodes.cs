// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Pict;

/// <summary>Dispatches QuickDraw version 1 and 2 picture records.</summary>
internal static class PictOpcodes
{
    /// <summary>The byte count of a QuickDraw rectangle.</summary>
    private const int RectBytes = 4 * sizeof(ushort);

    /// <summary>The shift that extracts the encoded size from an extended opcode.</summary>
    private const int OpcodeHighByte = 8;

    /// <summary>The final opcode that updates drawing state without drawing.</summary>
    private const ushort LastState = 0x1F;

    /// <summary>The clipping region opcode.</summary>
    private const ushort Clip = 0x01;

    /// <summary>The background pattern opcode.</summary>
    private const ushort BackgroundPattern = 0x02;

    /// <summary>The pen-size opcode.</summary>
    private const ushort PenSize = 0x07;

    /// <summary>The pen-mode opcode.</summary>
    private const ushort PenMode = 0x08;

    /// <summary>The pen-pattern opcode.</summary>
    private const ushort PenPattern = 0x09;

    /// <summary>The fill-pattern opcode.</summary>
    private const ushort FillPattern = 0x0A;

    /// <summary>The rounded rectangle corner size opcode.</summary>
    private const ushort OvalSize = 0x0B;

    /// <summary>The opcode for an original QuickDraw foreground color.</summary>
    private const ushort Foreground = 0x0E;

    /// <summary>The opcode for an original QuickDraw background color.</summary>
    private const ushort Background = 0x0F;

    /// <summary>The opcode for an RGB QuickDraw foreground color.</summary>
    private const ushort RgbForeground = 0x1A;

    /// <summary>The opcode for an RGB QuickDraw background color.</summary>
    private const ushort RgbBackground = 0x1B;

    /// <summary>The short comment opcode.</summary>
    private const ushort ShortComment = 0xA0;

    /// <summary>The long comment opcode.</summary>
    private const ushort LongComment = 0xA1;

    /// <summary>Clears the flags in a group of four byte-sized opcodes.</summary>
    private const int FourOpcodeMask = 0xFC;

    /// <summary>The first reserved low opcode with a word-counted payload.</summary>
    private const ushort FirstLowExtension = 0x24;

    /// <summary>The first extended text-state opcode with a word-counted payload.</summary>
    private const ushort FirstTextExtension = 0x2C;

    /// <summary>The first QuickDraw arc opcode.</summary>
    private const ushort FirstArc = 0x60;

    /// <summary>The first QuickDraw arc opcode without a bounds rectangle.</summary>
    private const ushort FirstSameArc = 0x68;

    /// <summary>The first QuickDraw polygon opcode.</summary>
    private const ushort FirstPolygon = 0x70;

    /// <summary>Selects the verb of an arc or polygon opcode, including the same-shape bit.</summary>
    private const int VerbMask = 0x0F;

    /// <summary>Selects the opcode family and whether its record reuses geometry.</summary>
    private const int FamilyAndSameMask = 0xF8;

    /// <summary>The first reserved verb with a new shape.</summary>
    private const int FirstReservedVerb = 0x05;

    /// <summary>The first verb that reuses the last shape of the same family.</summary>
    private const int FirstSameVerb = 0x08;

    /// <summary>The first reserved verb that reuses the last shape.</summary>
    private const int FirstReservedSameVerb = 0x0D;

    /// <summary>The first byte-sized reserved opcode without a payload in its group.</summary>
    private const ushort FirstEmptyByteExtension = 0xB0;

    /// <summary>The first byte-sized reserved opcode with a long payload length.</summary>
    private const ushort FirstLongByteExtension = 0xD0;

    /// <summary>The first word-sized reserved opcode without a payload.</summary>
    private const ushort FirstEmptyWordExtension = 0x8000;

    /// <summary>The first word-sized reserved opcode with a long payload length.</summary>
    private const ushort FirstLongWordExtension = 0x8100;

    /// <summary>The opcode for embedded compressed QuickTime pictures.</summary>
    private const ushort CompressedQuickTime = 0x8200;

    /// <summary>The opcode for embedded uncompressed QuickTime pictures.</summary>
    private const ushort UncompressedQuickTime = 0x8201;

    /// <summary>The byte count of a QuickDraw RGB color.</summary>
    private const sbyte RgbSize = 3 * sizeof(ushort);

    /// <summary>Gets the fixed payload sizes for passive low opcodes, with -1 marking unsupported operations.</summary>
    private static ReadOnlySpan<sbyte> PassiveStateSize =>
    [
        0, -1, -1, sizeof(ushort), 1, sizeof(ushort), sizeof(uint), -1,
        -1, -1, -1, -1, -1, sizeof(ushort), -1, -1,
        sizeof(ulong), -1, -1, -1, -1, sizeof(ushort), sizeof(ushort), 0,
        0, 0, -1, -1, -1, RgbSize, 0, RgbSize,
    ];

    /// <summary>Executes a single opcode after the reader has aligned to its boundary.</summary>
    /// <param name="opcode">The QuickDraw operation.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    /// <param name="canvas">The graphics state including its output span.</param>
    /// <param name="versionTwo">Whether version 2 extensions are permitted.</param>
    internal static void Play(ushort opcode, ref PictReader reader, ref PictCanvas canvas, bool versionTwo)
    {
        if (opcode <= LastState)
        {
            ReadDrawingState(opcode, ref reader, ref canvas);
            return;
        }

        if (PictBitmaps.Matches(opcode, versionTwo))
        {
            PictBitmaps.Play(opcode, ref reader, ref canvas, versionTwo);
            return;
        }

        if (PictShapes.Matches(opcode))
        {
            PictShapes.Play(opcode, ref reader, ref canvas);
            return;
        }

        if (opcode is ShortComment or LongComment)
        {
            ReadComment(opcode, ref reader);
            return;
        }

        SkipReserved(opcode, ref reader, versionTwo);
    }

    /// <summary>Applies a clip or a change to persistent pen and pattern settings.</summary>
    /// <param name="opcode">The drawing state opcode.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    /// <param name="canvas">The graphics port holding the state to update.</param>
    private static void ReadDrawingState(ushort opcode, ref PictReader reader, ref PictCanvas canvas)
    {
        switch (opcode)
        {
            case Clip:
            {
                canvas.Clip = canvas.Frame.Intersect(reader.ReadRectRegion());
                break;
            }

            case BackgroundPattern:
            {
                canvas.BackgroundPattern = reader.ReadPattern();
                break;
            }

            case PenSize:
            {
                canvas.PenSize = reader.ReadPoint();
                break;
            }

            case PenMode:
            {
                canvas.PenMode = reader.ReadWord();
                break;
            }

            case PenPattern:
            {
                canvas.PenPattern = reader.ReadPattern();
                break;
            }

            case FillPattern:
            {
                canvas.FillPattern = reader.ReadPattern();
                break;
            }

            case OvalSize:
            {
                canvas.OvalSize = reader.ReadPoint();
                break;
            }

            default:
            {
                ReadColorState(opcode, ref reader, ref canvas);
                break;
            }
        }
    }

    /// <summary>Updates foreground or background colors in older and newer representations.</summary>
    /// <param name="opcode">The color state opcode, or a passive setting.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    /// <param name="canvas">The graphics port holding the colors.</param>
    private static void ReadColorState(ushort opcode, ref PictReader reader, ref PictCanvas canvas)
    {
        switch (opcode)
        {
            case Foreground:
            {
                canvas.Foreground = PictColor.FromQuickDraw(reader.ReadLong());
                break;
            }

            case Background:
            {
                canvas.Background = PictColor.FromQuickDraw(reader.ReadLong());
                break;
            }

            case RgbForeground:
            {
                canvas.Foreground = reader.ReadRgb();
                break;
            }

            case RgbBackground:
            {
                canvas.Background = reader.ReadRgb();
                break;
            }

            default:
            {
                SkipPassiveState(opcode, ref reader);
                break;
            }
        }
    }

    /// <summary>Skips a known record that has no effect on supported drawing operations.</summary>
    /// <param name="opcode">An operation in the low state opcode range.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipPassiveState(ushort opcode, ref PictReader reader)
    {
        var size = PassiveStateSize[opcode];
        if (size < 0)
        {
            throw Unsupported(opcode);
        }

        reader.Skip(size);
    }

    /// <summary>Consumes a short or long QuickDraw comment without interpreting its content.</summary>
    /// <param name="opcode">The comment opcode.</param>
    /// <param name="reader">The input positioned at the comment kind.</param>
    private static void ReadComment(ushort opcode, ref PictReader reader)
    {
        reader.Skip(sizeof(ushort));
        if (opcode == LongComment)
        {
            reader.Skip(reader.ReadWord());
        }
    }

    /// <summary>Skips a version 2 extension according to its standardized payload size.</summary>
    /// <param name="opcode">The operation that does not draw a supported primitive.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    /// <param name="versionTwo">Whether reserved extension records are allowed.</param>
    private static void SkipReserved(ushort opcode, ref PictReader reader, bool versionTwo)
    {
        if (!versionTwo)
        {
            throw Unsupported(opcode);
        }

        if (opcode < PictBitmaps.BitsRect)
        {
            SkipLowExtension(opcode, ref reader);
            return;
        }

        if (opcode <= byte.MaxValue)
        {
            SkipByteExtension(opcode, ref reader);
            return;
        }

        SkipWordExtension(opcode, ref reader);
    }

    /// <summary>Skips reserved low opcodes with fixed or word-counted payloads.</summary>
    /// <param name="opcode">The opcode below the first bitmap group.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipLowExtension(ushort opcode, ref PictReader reader)
    {
        if ((opcode & FourOpcodeMask) is FirstLowExtension or FirstTextExtension)
        {
            reader.Skip(reader.ReadWord());
            return;
        }

        if (opcode < FirstArc)
        {
            throw Unsupported(opcode);
        }

        SkipShapeExtension(opcode, ref reader);
    }

    /// <summary>Consumes the reserved verbs for the arc and polygon families.</summary>
    /// <param name="opcode">The arc or polygon operation.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipShapeExtension(ushort opcode, ref PictReader reader)
    {
        var verb = opcode & VerbMask;
        if (verb < FirstReservedVerb || verb is >= FirstSameVerb and < FirstReservedSameVerb)
        {
            throw Unsupported(opcode);
        }

        reader.Skip((opcode & FamilyAndSameMask) switch
        {
            FirstArc => RectBytes + sizeof(uint),
            FirstSameArc => sizeof(uint),
            FirstPolygon => reader.ReadWord() - sizeof(ushort),
            _ => 0,
        });
    }

    /// <summary>Skips reserved opcodes between CopyBits and EndPic.</summary>
    /// <param name="opcode">The opcode in the upper byte-sized range.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipByteExtension(ushort opcode, ref PictReader reader)
    {
        if (opcode >= FirstLongByteExtension)
        {
            reader.SkipLongRecord();
            return;
        }

        if (opcode < FirstEmptyByteExtension)
        {
            reader.Skip(reader.ReadWord());
        }
    }

    /// <summary>Skips a word extension, except QuickTime operations that affect output.</summary>
    /// <param name="opcode">The opcode above the byte-sized range.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipWordExtension(ushort opcode, ref PictReader reader)
    {
        if (opcode < FirstEmptyWordExtension)
        {
            reader.Skip((opcode >> OpcodeHighByte) * sizeof(ushort));
            return;
        }

        if (opcode is CompressedQuickTime or UncompressedQuickTime)
        {
            throw Unsupported(opcode);
        }

        if (opcode >= FirstLongWordExtension)
        {
            reader.SkipLongRecord();
        }
    }

    /// <summary>Creates an error identifying the drawing instruction that cannot be played.</summary>
    /// <param name="opcode">The unsupported opcode.</param>
    /// <returns>The exception for the unsupported drawing instruction.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static NotSupportedException Unsupported(ushort opcode) => new($"PICT opcode 0x{opcode:X4} is not supported.");
}
