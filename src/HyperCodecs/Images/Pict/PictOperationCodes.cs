// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Pict;

/// <summary>Dispatches QuickDraw version 1 and 2 picture records.</summary>
internal static class PictOperationCodes
{
    /// <summary>The byte count of a QuickDraw rectangle.</summary>
    private const int RectangleBytes = 4 * sizeof(ushort);

    /// <summary>The shift that extracts the encoded size from an extended operation code.</summary>
    private const int OperationCodeHighByte = 8;

    /// <summary>The final operation code that updates drawing state without drawing.</summary>
    private const ushort LastState = 0x1F;

    /// <summary>The clipping region operation code.</summary>
    private const ushort Clip = 0x01;

    /// <summary>The background pattern operation code.</summary>
    private const ushort BackgroundPattern = 0x02;

    /// <summary>The pen-size operation code.</summary>
    private const ushort PenSize = 0x07;

    /// <summary>The pen-mode operation code.</summary>
    private const ushort PenMode = 0x08;

    /// <summary>The pen-pattern operation code.</summary>
    private const ushort PenPattern = 0x09;

    /// <summary>The fill-pattern operation code.</summary>
    private const ushort FillPattern = 0x0A;

    /// <summary>The rounded rectangle corner size operation code.</summary>
    private const ushort OvalSize = 0x0B;

    /// <summary>The operation code for an original QuickDraw foreground color.</summary>
    private const ushort Foreground = 0x0E;

    /// <summary>The operation code for an original QuickDraw background color.</summary>
    private const ushort Background = 0x0F;

    /// <summary>The operation code for an RGB QuickDraw foreground color.</summary>
    private const ushort RedGreenBlueForeground = 0x1A;

    /// <summary>The operation code for an RGB QuickDraw background color.</summary>
    private const ushort RedGreenBlueBackground = 0x1B;

    /// <summary>The short comment operation code.</summary>
    private const ushort ShortComment = 0xA0;

    /// <summary>The long comment operation code.</summary>
    private const ushort LongComment = 0xA1;

    /// <summary>Clears the flags in a group of four byte-sized operation codes.</summary>
    private const int FourOperationCodeMask = 0xFC;

    /// <summary>The first reserved low operation code with a word-counted payload.</summary>
    private const ushort FirstLowExtension = 0x24;

    /// <summary>The first extended text-state operation code with a word-counted payload.</summary>
    private const ushort FirstTextExtension = 0x2C;

    /// <summary>The first QuickDraw arc operation code.</summary>
    private const ushort FirstArc = 0x60;

    /// <summary>The first QuickDraw arc operation code without a bounds rectangle.</summary>
    private const ushort FirstSameArc = 0x68;

    /// <summary>The first QuickDraw polygon operation code.</summary>
    private const ushort FirstPolygon = 0x70;

    /// <summary>Selects the verb of an arc or polygon operation code, including the same-shape bit.</summary>
    private const int VerbMask = 0x0F;

    /// <summary>Selects the operation code family and whether its record reuses geometry.</summary>
    private const int FamilyAndSameMask = 0xF8;

    /// <summary>The first reserved verb with a new shape.</summary>
    private const int FirstReservedVerb = 0x05;

    /// <summary>The first verb that reuses the last shape of the same family.</summary>
    private const int FirstSameVerb = 0x08;

    /// <summary>The first reserved verb that reuses the last shape.</summary>
    private const int FirstReservedSameVerb = 0x0D;

    /// <summary>The first byte-sized reserved operation code without a payload in its group.</summary>
    private const ushort FirstEmptyByteExtension = 0xB0;

    /// <summary>The first byte-sized reserved operation code with a long payload length.</summary>
    private const ushort FirstLongByteExtension = 0xD0;

    /// <summary>The first word-sized reserved operation code without a payload.</summary>
    private const ushort FirstEmptyWordExtension = 0x8000;

    /// <summary>The first word-sized reserved operation code with a long payload length.</summary>
    private const ushort FirstLongWordExtension = 0x8100;

    /// <summary>The operation code for embedded compressed QuickTime pictures.</summary>
    private const ushort CompressedQuickTime = 0x8200;

    /// <summary>The operation code for embedded uncompressed QuickTime pictures.</summary>
    private const ushort UncompressedQuickTime = 0x8201;

    /// <summary>The byte count of a QuickDraw RGB color.</summary>
    private const sbyte RedGreenBlueSize = 3 * sizeof(ushort);

    /// <summary>Gets the fixed payload sizes for passive low operation codes, with -1 marking unsupported operations.</summary>
    private static ReadOnlySpan<sbyte> PassiveStateSize =>
    [
        0, -1, -1, sizeof(ushort), 1, sizeof(ushort), sizeof(uint), -1,
        -1, -1, -1, -1, -1, sizeof(ushort), -1, -1,
        sizeof(ulong), -1, -1, -1, -1, sizeof(ushort), sizeof(ushort), 0,
        0, 0, -1, -1, -1, RedGreenBlueSize, 0, RedGreenBlueSize,
    ];

    /// <summary>Executes a single operation code after the reader has aligned to its boundary.</summary>
    /// <param name="operationCode">The QuickDraw operation.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    /// <param name="canvas">The graphics state including its output span.</param>
    /// <param name="versionTwo">Whether version 2 extensions are permitted.</param>
    internal static void Play(ushort operationCode, ref PictReader reader, ref PictCanvas canvas, bool versionTwo)
    {
        if (operationCode <= LastState)
        {
            ReadDrawingState(operationCode, ref reader, ref canvas);
            return;
        }

        if (PictBitmaps.Matches(operationCode, versionTwo))
        {
            PictBitmaps.Play(operationCode, ref reader, ref canvas, versionTwo);
            return;
        }

        if (PictShapes.Matches(operationCode))
        {
            PictShapes.Play(operationCode, ref reader, ref canvas);
            return;
        }

        if (operationCode is ShortComment or LongComment)
        {
            ReadComment(operationCode, ref reader);
            return;
        }

        SkipReserved(operationCode, ref reader, versionTwo);
    }

    /// <summary>Applies a clip or a change to persistent pen and pattern settings.</summary>
    /// <param name="operationCode">The drawing state operation code.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    /// <param name="canvas">The graphics port holding the state to update.</param>
    private static void ReadDrawingState(ushort operationCode, ref PictReader reader, ref PictCanvas canvas)
    {
        switch (operationCode)
        {
            case Clip:
            {
                canvas.Clip = canvas.Frame.Intersect(reader.ReadRectangleRegion());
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
                ReadColorState(operationCode, ref reader, ref canvas);
                break;
            }
        }
    }

    /// <summary>Updates foreground or background colors in older and newer representations.</summary>
    /// <param name="operationCode">The color state operation code, or a passive setting.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    /// <param name="canvas">The graphics port holding the colors.</param>
    private static void ReadColorState(ushort operationCode, ref PictReader reader, ref PictCanvas canvas)
    {
        switch (operationCode)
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

            case RedGreenBlueForeground:
            {
                canvas.Foreground = reader.ReadRedGreenBlue();
                break;
            }

            case RedGreenBlueBackground:
            {
                canvas.Background = reader.ReadRedGreenBlue();
                break;
            }

            default:
            {
                SkipPassiveState(operationCode, ref reader);
                break;
            }
        }
    }

    /// <summary>Skips a known record that has no effect on supported drawing operations.</summary>
    /// <param name="operationCode">An operation in the low state operation code range.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipPassiveState(ushort operationCode, ref PictReader reader)
    {
        var size = PassiveStateSize[operationCode];
        if (size < 0)
        {
            throw Unsupported(operationCode);
        }

        reader.Skip(size);
    }

    /// <summary>Consumes a short or long QuickDraw comment without interpreting its content.</summary>
    /// <param name="operationCode">The comment operation code.</param>
    /// <param name="reader">The input positioned at the comment kind.</param>
    private static void ReadComment(ushort operationCode, ref PictReader reader)
    {
        reader.Skip(sizeof(ushort));
        if (operationCode == LongComment)
        {
            reader.Skip(reader.ReadWord());
        }
    }

    /// <summary>Skips a version 2 extension according to its standardized payload size.</summary>
    /// <param name="operationCode">The operation that does not draw a supported primitive.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    /// <param name="versionTwo">Whether reserved extension records are allowed.</param>
    private static void SkipReserved(ushort operationCode, ref PictReader reader, bool versionTwo)
    {
        if (!versionTwo)
        {
            throw Unsupported(operationCode);
        }

        if (operationCode < PictBitmaps.BitsRectangle)
        {
            SkipLowExtension(operationCode, ref reader);
            return;
        }

        if (operationCode <= byte.MaxValue)
        {
            SkipByteExtension(operationCode, ref reader);
            return;
        }

        SkipWordExtension(operationCode, ref reader);
    }

    /// <summary>Skips reserved low operation codes with fixed or word-counted payloads.</summary>
    /// <param name="operationCode">The operation code below the first bitmap group.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipLowExtension(ushort operationCode, ref PictReader reader)
    {
        if ((operationCode & FourOperationCodeMask) is FirstLowExtension or FirstTextExtension)
        {
            reader.Skip(reader.ReadWord());
            return;
        }

        if (operationCode < FirstArc)
        {
            throw Unsupported(operationCode);
        }

        SkipShapeExtension(operationCode, ref reader);
    }

    /// <summary>Consumes the reserved verbs for the arc and polygon families.</summary>
    /// <param name="operationCode">The arc or polygon operation.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipShapeExtension(ushort operationCode, ref PictReader reader)
    {
        var verb = operationCode & VerbMask;
        if (verb < FirstReservedVerb || verb is >= FirstSameVerb and < FirstReservedSameVerb)
        {
            throw Unsupported(operationCode);
        }

        reader.Skip((operationCode & FamilyAndSameMask) switch
        {
            FirstArc => RectangleBytes + sizeof(uint),
            FirstSameArc => sizeof(uint),
            FirstPolygon => reader.ReadWord() - sizeof(ushort),
            _ => 0,
        });
    }

    /// <summary>Skips reserved operation codes between CopyBits and EndPic.</summary>
    /// <param name="operationCode">The operation code in the upper byte-sized range.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipByteExtension(ushort operationCode, ref PictReader reader)
    {
        if (operationCode >= FirstLongByteExtension)
        {
            reader.SkipLongRecord();
            return;
        }

        if (operationCode < FirstEmptyByteExtension)
        {
            reader.Skip(reader.ReadWord());
        }
    }

    /// <summary>Skips a word extension, except QuickTime operations that affect output.</summary>
    /// <param name="operationCode">The operation code above the byte-sized range.</param>
    /// <param name="reader">The input positioned at the first payload byte.</param>
    private static void SkipWordExtension(ushort operationCode, ref PictReader reader)
    {
        if (operationCode < FirstEmptyWordExtension)
        {
            reader.Skip((operationCode >> OperationCodeHighByte) * sizeof(ushort));
            return;
        }

        if (operationCode is CompressedQuickTime or UncompressedQuickTime)
        {
            throw Unsupported(operationCode);
        }

        if (operationCode >= FirstLongWordExtension)
        {
            reader.SkipLongRecord();
        }
    }

    /// <summary>Creates an error identifying the drawing instruction that cannot be played.</summary>
    /// <param name="operationCode">The unsupported operation code.</param>
    /// <returns>The exception for the unsupported drawing instruction.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static NotSupportedException Unsupported(ushort operationCode) => new($"PICT opcode 0x{operationCode:X4} is not supported.");
}
