// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Text;

namespace HyperCodecs.Images.Eps;

/// <summary>Renders an allowlisted subset of literal PostScript drawing operators.</summary>
internal static class EpsArtwork
{
    /// <summary>The number of numeric operands supported without dynamic allocation.</summary>
    private const int MaximumOperands = 64;

    /// <summary>Converts drawing syntax into an isolated managed raster.</summary>
    /// <param name="source">The EPS PostScript section.</param>
    /// <param name="bounds">The drawing rectangle in PostScript points.</param>
    /// <param name="size">The requested output dimensions in pixels.</param>
    /// <param name="destination">The packed RGBA8 destination.</param>
    /// <param name="cancellationToken">Cancels parsing and copying output pixels.</param>
    internal static void Render(ReadOnlySpan<byte> source, EpsBounds bounds, ImageSize size, Span<byte> destination, CancellationToken cancellationToken)
    {
        var extent = bounds.RasterSize;
        if (extent.Width == 0 || extent.Height == 0)
        {
            destination.Clear();
            return;
        }

        var scaleX = (float)size.Width / extent.Width;
        var scaleY = (float)size.Height / extent.Height;
        destination.Clear();
        Span<float> storage = stackalloc float[MaximumOperands];
        var operands = new EpsOperands(storage);
        scoped var state = new EpsDrawingState(new(scaleX, 0, 0, -scaleY, -(float)bounds.Left * scaleX, bounds.Top * scaleY), new(size, destination, cancellationToken));
        ReadCommands(source, ref state, ref operands, cancellationToken);
    }

    /// <summary>Reads numbers and exact operator names without evaluating general PostScript syntax.</summary>
    /// <param name="source">The EPS PostScript section.</param>
    /// <param name="state">The active graphics state.</param>
    /// <param name="operands">The bounded numeric operand stack.</param>
    /// <param name="cancellationToken">Cancels interpretation.</param>
    /// <exception cref="InvalidDataException">The document leaves unbalanced operands or graphics state.</exception>
    private static void ReadCommands(ReadOnlySpan<byte> source, scoped ref EpsDrawingState state, scoped ref EpsOperands operands, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source = EpsText.TrimStart(source);
            if (source.IsEmpty)
            {
                break;
            }

            if (source[0] == '%')
            {
                if (ReadComment(EpsText.ReadLine(ref source)))
                {
                    break;
                }

                continue;
            }

            RunToken(EpsText.ReadCommand(ref source), ref state, ref operands);
        }

        if (!operands.IsEmpty || state.SavedFrames is { Count: > 0 })
        {
            throw new InvalidDataException("The managed EPS drawing did not balance its operands or graphics state.");
        }
    }

    /// <summary>Processes one literal numeric operand or a command from the drawing allowlist.</summary>
    /// <param name="token">The next whitespace-separated token.</param>
    /// <param name="state">The active graphics state.</param>
    /// <param name="operands">The numeric operand stack.</param>
    private static void RunToken(scoped ReadOnlySpan<byte> token, scoped ref EpsDrawingState state, scoped ref EpsOperands operands)
    {
        if (Utf8Parser.TryParse(token, out float value, out var used) && used == token.Length && float.IsFinite(value))
        {
            operands.Push(value);
            return;
        }

        EpsOperators.Run(token, ref state, ref operands);
    }

    /// <summary>Recognizes the end marker and refuses nested programs or opaque PostScript data.</summary>
    /// <param name="comment">The PostScript comment.</param>
    /// <returns>Whether processing ends at the comment.</returns>
    /// <exception cref="NotSupportedException">The artwork contains opaque data or a nested program.</exception>
    private static bool ReadComment(ReadOnlySpan<byte> comment)
    {
        if (comment.StartsWith("%%BeginDocument:"u8) || comment.StartsWith("%%BeginFile:"u8)
            || comment.StartsWith("%%BeginBinary:"u8) || comment.StartsWith("%%BeginData:"u8))
        {
            throw new NotSupportedException("Nested PostScript programs and opaque data are not supported in EPS artwork.");
        }

        return comment.TrimEnd(" \t"u8).SequenceEqual("%%EOF"u8);
    }
}
