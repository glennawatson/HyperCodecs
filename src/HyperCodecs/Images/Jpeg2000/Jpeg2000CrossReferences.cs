// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Resolves local cross-references to JPX presentation boxes (T.801 M.11.4).</summary>
internal static class Jpeg2000CrossReferences
{
    /// <summary>The box containing a target type and fragment list.</summary>
    internal const uint BoxType = 0x63726566;

    /// <summary>Measures the scratch needed by one codestream or layer header.</summary>
    /// <param name="source">The complete file containing referenced ranges.</param>
    /// <param name="boxes">The header's immediate children.</param>
    /// <param name="token">Cancels scanning and range validation.</param>
    /// <returns>The total length of noncontiguous referenced payloads.</returns>
    /// <exception cref="InvalidDataException">The referenced payload lengths do not fit in one span.</exception>
    internal static int GetScratchByteCount(ReadOnlySpan<byte> source, ReadOnlySpan<byte> boxes, CancellationToken token)
    {
        var length = 0;
        while (!boxes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var payload = Jp2Boxes.ReadBox(ref boxes, out var type);
            if (type != BoxType)
            {
                continue;
            }

            _ = Read(source, payload, token, out _, out var fragments);
            length = AddLength(length, fragments.ByteCount);
        }

        return length;
    }

    /// <summary>Returns a contiguous box payload, assembling local scattered ranges in separate scratch.</summary>
    /// <param name="source">The complete file containing referenced ranges.</param>
    /// <param name="reference">The cross-reference payload without its box header.</param>
    /// <param name="scratch">Unused assembly storage.</param>
    /// <param name="token">Cancels range validation and assembly.</param>
    /// <param name="type">The referenced type, or zero for optional metadata the image reader does not use.</param>
    /// <param name="used">The number of scratch bytes used.</param>
    /// <returns>The referenced payload, without an enclosing box header.</returns>
    /// <exception cref="NotSupportedException">The reference needs a separate caller-owned buffer.</exception>
    internal static ReadOnlySpan<byte> Resolve(ReadOnlySpan<byte> source, ReadOnlySpan<byte> reference, Span<byte> scratch, CancellationToken token, out uint type, out int used)
    {
        var payload = Read(source, reference, token, out type, out var fragments);
        used = fragments.ByteCount;
        if (used == 0)
        {
            return payload;
        }

        if (scratch.IsEmpty)
        {
            throw new NotSupportedException("Use GetFileMetadata with a presentation buffer for scattered JPX cross-references.");
        }

        return Jpeg2000Fragments.Copy(source, fragments, scratch, token);
    }

    /// <summary>Adds two validated assembly lengths.</summary>
    /// <param name="length">The scratch already required.</param>
    /// <param name="additional">The next payload length.</param>
    /// <returns>The combined scratch length.</returns>
    /// <exception cref="InvalidDataException">The combined size cannot fit in a span.</exception>
    internal static int AddLength(int length, int additional) => additional <= int.MaxValue - length
        ? length + additional
        : throw new InvalidDataException("Scattered JPX presentation metadata does not fit in one buffer.");

    /// <summary>Checks whether a box affects the presentation.</summary>
    /// <param name="type">The referenced box type.</param>
    /// <returns>Whether the image needs the contents.</returns>
    internal static bool IsPresentation(uint type)
    {
        const uint ColorGroup = 0x63677270;
        const uint Color = 0x636F6C72;
        const uint Definitions = 0x63646566;
        const uint Opacity = 0x6F706374;
        const uint Registration = 0x63726567;
        const uint Palette = 0x70636C72;
        const uint Mapping = 0x636D6170;
        return type is ColorGroup or Color or Definitions or Opacity or Registration or Palette or Mapping;
    }

    /// <summary>Reads a supported presentation target and validates its fragment list.</summary>
    /// <param name="source">The complete file containing referenced ranges.</param>
    /// <param name="reference">The cross-reference payload without its box header.</param>
    /// <param name="token">Cancels checking ranges.</param>
    /// <param name="type">The presentation target, or zero if not used.</param>
    /// <param name="fragments">The validated fragments if the data cannot be borrowed.</param>
    /// <returns>A borrowed contiguous payload when available.</returns>
    /// <exception cref="InvalidDataException">The target type is missing or is another cross-reference.</exception>
    private static ReadOnlySpan<byte> Read(ReadOnlySpan<byte> source, ReadOnlySpan<byte> reference, CancellationToken token, out uint type, out Jpeg2000FragmentList fragments)
    {
        if (reference.Length < sizeof(uint))
        {
            throw new InvalidDataException("A JPX cross-reference has no target type.");
        }

        type = BinaryPrimitives.ReadUInt32BigEndian(reference);
        if (type == BoxType)
        {
            throw new InvalidDataException("A JPX cross-reference cannot refer to another cross-reference.");
        }

        if (IsPresentation(type))
        {
            return Jpeg2000Fragments.Read(source, reference[sizeof(uint)..], token, out fragments);
        }

        type = 0;
        fragments = default;
        return [];
    }
}
