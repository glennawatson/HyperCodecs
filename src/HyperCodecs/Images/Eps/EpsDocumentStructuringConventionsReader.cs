// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Eps;

/// <summary>Discovers outer document structuring conventions comments without interpreting PostScript.</summary>
internal static class EpsDocumentStructuringConventionsReader
{
    /// <summary>Reads a required bounding box and the optional EPSI preview descriptor.</summary>
    /// <param name="source">The PostScript section.</param>
    /// <param name="cancellationToken">Cancels processing document structuring conventions comments.</param>
    /// <returns>The outer EPS metadata.</returns>
    /// <exception cref="InvalidDataException">The outer document is missing required document structuring conventions comments.</exception>
    internal static EpsDocumentStructuringConventions Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var remaining = source;
        if (!EpsText.HasHeader(EpsText.ReadLine(ref remaining)))
        {
            throw new InvalidDataException("The PostScript section does not start with an EPS header.");
        }

        var state = new EpsDocumentStructuringConventionsState(default, default, 0, true, false, false);
        while (!remaining.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = EpsText.ReadLine(ref remaining);
            var offset = source.Length - remaining.Length;
            if (state.Depth == 0 && line.TrimEnd(" \t"u8).SequenceEqual("%%EOF"u8))
            {
                break;
            }

            state = ReadComment(state, line, ref remaining, offset, cancellationToken);
        }

        if (state.Depth != 0 || state.Bounds is not EpsBounds bounds)
        {
            throw new InvalidDataException("The EPS document has unclosed DSC comments or no bounding box.");
        }

        return new(bounds, state.Preview);
    }

    /// <summary>Handles document structuring conventions nesting and counted data before reading outer comments.</summary>
    /// <param name="state">The comments read so far.</param>
    /// <param name="line">The next PostScript line.</param>
    /// <param name="remaining">The text after the line.</param>
    /// <param name="offset">The byte offset at the beginning of the remaining text.</param>
    /// <param name="cancellationToken">Cancels section discovery.</param>
    /// <returns>The updated document structuring conventions state.</returns>
    /// <exception cref="InvalidDataException">An EPS document end marker is unmatched.</exception>
    private static EpsDocumentStructuringConventionsState ReadComment(
        in EpsDocumentStructuringConventionsState state,
        scoped ReadOnlySpan<byte> line,
        ref ReadOnlySpan<byte> remaining,
        int offset,
        CancellationToken cancellationToken)
    {
        line = line.TrimEnd(" \t"u8);
        if (StartsScope(line))
        {
            return state with { Depth = state.Depth + 1, InHeader = false };
        }

        if (EndsScope(line))
        {
            return state with { Depth = state.Depth > 0 ? state.Depth - 1 : throw new InvalidDataException("Unmatched EPS document end.") };
        }

        var beginBinary = "%%BeginBinary:"u8;
        var beginData = "%%BeginData:"u8;
        var prefix = line.StartsWith(beginBinary) ? beginBinary : ReadOnlySpan<byte>.Empty;
        if (prefix.IsEmpty && line.StartsWith(beginData))
        {
            prefix = beginData;
        }

        if (!prefix.IsEmpty)
        {
            SkipData(line[prefix.Length..], ref remaining, cancellationToken);
            return state with { InHeader = false };
        }

        return state.Depth == 0 ? ReadOuterComment(state, line, ref remaining, offset, cancellationToken) : state;
    }

    /// <summary>Reads comments that apply to the outer document.</summary>
    /// <param name="state">The comments read so far.</param>
    /// <param name="line">The next top-level PostScript line.</param>
    /// <param name="remaining">The text after the line.</param>
    /// <param name="offset">The byte offset at the beginning of the remaining text.</param>
    /// <param name="cancellationToken">Cancels section discovery.</param>
    /// <returns>The updated document structuring conventions state.</returns>
    /// <exception cref="InvalidDataException">The document declares more than one preview.</exception>
    private static EpsDocumentStructuringConventionsState ReadOuterComment(
        in EpsDocumentStructuringConventionsState state,
        scoped ReadOnlySpan<byte> line,
        ref ReadOnlySpan<byte> remaining,
        int offset,
        CancellationToken cancellationToken)
    {
        var beginPreview = "%%BeginPreview:"u8;
        var boundingBox = "%%BoundingBox:"u8;
        if (line.SequenceEqual("%%Trailer"u8))
        {
            return state with { InHeader = false, InTrailer = true };
        }

        if (line.StartsWith(beginPreview) && !state.InTrailer)
        {
            if (state.Preview.Data.Length != 0)
            {
                throw new InvalidDataException("The EPS document has more than one EPSI preview.");
            }

            var preview = EpsPreview.Read(line[beginPreview.Length..], ref remaining, offset, cancellationToken);
            return state with { Preview = preview, InHeader = false };
        }

        if (line.StartsWith(boundingBox))
        {
            return ReadBoundingBox(state, EpsText.TrimStart(line[boundingBox.Length..]));
        }

        return EndsHeader(line) ? state with { InHeader = false } : state;
    }

    /// <summary>Reads a header bounding box or resolves its trailer declaration.</summary>
    /// <param name="state">The comments read so far.</param>
    /// <param name="text">The bounding box arguments.</param>
    /// <returns>The updated document structuring conventions state.</returns>
    /// <exception cref="InvalidDataException">The document declares a bounding box more than once.</exception>
    private static EpsDocumentStructuringConventionsState ReadBoundingBox(in EpsDocumentStructuringConventionsState state, ReadOnlySpan<byte> text)
    {
        if (state.InHeader && text.SequenceEqual("(atend)"u8))
        {
            return DeferBounds(state);
        }

        if (state.InHeader && state.DeferredBounds)
        {
            throw new InvalidDataException("An EPS bounding box declared at end cannot be set in the header.");
        }

        if (!state.InHeader && !(state.InTrailer && state.DeferredBounds))
        {
            return state;
        }

        if (state.Bounds is not null)
        {
            throw new InvalidDataException("The EPS document has more than one bounding box.");
        }

        return state with { Bounds = ParseBounds(text) };
    }

    /// <summary>Records that the trailer must supply the bounding box.</summary>
    /// <param name="state">The comments read so far.</param>
    /// <returns>The updated document structuring conventions state.</returns>
    /// <exception cref="InvalidDataException">A bounding box declaration precedes this one.</exception>
    private static EpsDocumentStructuringConventionsState DeferBounds(in EpsDocumentStructuringConventionsState state)
    {
        if (state.Bounds is not null || state.DeferredBounds)
        {
            throw new InvalidDataException("The EPS document has more than one bounding box.");
        }

        return state with { DeferredBounds = true };
    }

    /// <summary>Reads a complete four-integer bounding box with representable dimensions.</summary>
    /// <param name="text">The bounding box arguments.</param>
    /// <returns>The validated bounds.</returns>
    /// <exception cref="InvalidDataException">The bounds are malformed or do not enclose a representable area.</exception>
    private static EpsBounds ParseBounds(ReadOnlySpan<byte> text)
    {
        var bounds = new EpsBounds(EpsText.ReadInteger(ref text), EpsText.ReadInteger(ref text), EpsText.ReadInteger(ref text), EpsText.ReadInteger(ref text));
        if (!EpsText.TrimStart(text).IsEmpty
            || bounds.Right < bounds.Left || (long)bounds.Right - bounds.Left > int.MaxValue
            || bounds.Top < bounds.Bottom || (long)bounds.Top - bounds.Bottom > int.MaxValue)
        {
            throw new InvalidDataException("Invalid EPS bounding box.");
        }

        return bounds;
    }

    /// <summary>Checks whether the line terminates the document structuring conventions header.</summary>
    /// <param name="line">The next top-level PostScript line.</param>
    /// <returns>Whether later comments are outside the header.</returns>
    private static bool EndsHeader(ReadOnlySpan<byte> line) =>
        line.SequenceEqual("%%EndComments"u8) || (!line.IsEmpty && line[0] != '%');

    /// <summary>Identifies a document structuring conventions scope with its own comments.</summary>
    /// <param name="line">The candidate document structuring conventions comment.</param>
    /// <returns>Whether the comment starts a nested scope.</returns>
    private static bool StartsScope(ReadOnlySpan<byte> line) =>
        line.StartsWith("%%BeginDocument:"u8) || line.StartsWith("%%BeginFile:"u8) || line.StartsWith("%%BeginResource:"u8);

    /// <summary>Identifies the close of a nested document structuring conventions scope.</summary>
    /// <param name="line">The candidate document structuring conventions comment.</param>
    /// <returns>Whether the comment ends a nested scope.</returns>
    private static bool EndsScope(ReadOnlySpan<byte> line) =>
        line.SequenceEqual("%%EndDocument"u8) || line.SequenceEqual("%%EndFile"u8) || line.SequenceEqual("%%EndResource"u8);

    /// <summary>Skips counted opaque PostScript data before resuming document structuring conventions scanning.</summary>
    /// <param name="arguments">The document structuring conventions data comment arguments.</param>
    /// <param name="remaining">The text after the data comment.</param>
    /// <param name="cancellationToken">Cancels skipping counted lines.</param>
    /// <exception cref="InvalidDataException">The counted section extends beyond the document.</exception>
    private static void SkipData(scoped ReadOnlySpan<byte> arguments, ref ReadOnlySpan<byte> remaining, CancellationToken cancellationToken)
    {
        var count = EpsText.ReadInteger(ref arguments);
        var mode = EpsText.ReadWord(ref arguments);
        var unit = EpsText.ReadWord(ref arguments);
        if (count < 0 || count > remaining.Length)
        {
            throw new InvalidDataException("A DSC data section falls outside the EPS document.");
        }

        if (!mode.SequenceEqual("Lines"u8) && !unit.SequenceEqual("Lines"u8))
        {
            remaining = remaining[count..];
            return;
        }

        for (var line = 0; line < count; line++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (remaining.IsEmpty)
            {
                throw new InvalidDataException("A DSC data section is missing lines.");
            }

            _ = EpsText.ReadLine(ref remaining);
        }
    }
}
