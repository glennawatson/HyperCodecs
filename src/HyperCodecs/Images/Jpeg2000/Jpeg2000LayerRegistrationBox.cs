// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads the one-codestream JPX layer placement (T.801 M.11.7.7).</summary>
internal static class Jpeg2000LayerRegistrationBox
{
    /// <summary>The codestream registration box type.</summary>
    internal const uint BoxType = 0x63726567;

    /// <summary>The denominators, codestream number, steps and offsets for one codestream.</summary>
    internal const int PayloadBytes = (sizeof(ushort) * 3) + sizeof(uint);

    /// <summary>Finds the layer placement without resolving unrelated presentation or codestream data.</summary>
    /// <param name="file">The original JPX file and its layer header.</param>
    /// <param name="token">Cancels reading layer boxes and referenced ranges.</param>
    /// <returns>The single layer placement, when present.</returns>
    /// <exception cref="InvalidDataException">The layer contains more than one registration.</exception>
    internal static Jpeg2000LayerRegistration? ReadFromHeader(scoped in Jpeg2000FileBoxes file, CancellationToken token)
    {
        var boxes = file.HeaderBoxes.Layer.Payload;
        Jpeg2000LayerRegistration? registration = null;
        while (!boxes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var payload = Jp2Boxes.ReadBox(ref boxes, out var type);
            var referenced = type == Jpeg2000CrossReferences.BoxType && payload.Length >= sizeof(uint)
                && BinaryPrimitives.ReadUInt32BigEndian(payload) == BoxType;
            if (type != BoxType && !referenced)
            {
                continue;
            }

            if (registration.HasValue)
            {
                throw new InvalidDataException("The JPX layer contains more than one codestream registration.");
            }

            registration = referenced ? ReadReference(file.Source, payload, token) : Read(payload);
        }

        return registration;
    }

    /// <summary>Reads one codestream's scale and offset on the layer grid (T.801 M.11.7.7, Corrigendum 3).</summary>
    /// <param name="payload">The CREG payload, without the box header.</param>
    /// <returns>The explicit registration.</returns>
    /// <exception cref="InvalidDataException">The payload does not place the single codestream on a valid grid.</exception>
    internal static Jpeg2000LayerRegistration Read(ReadOnlySpan<byte> payload)
    {
        const int StepOffset = sizeof(uint) + sizeof(ushort);
        const int HorizontalOffset = StepOffset + sizeof(ushort);
        const int VerticalOffset = HorizontalOffset + 1;
        if (payload.Length != PayloadBytes || BinaryPrimitives.ReadUInt16BigEndian(payload[sizeof(uint)..]) != 0)
        {
            throw new InvalidDataException("JPX registration must describe the single available codestream.");
        }

        var value = new Jpeg2000LayerRegistration(
            BinaryPrimitives.ReadUInt16BigEndian(payload),
            BinaryPrimitives.ReadUInt16BigEndian(payload[sizeof(ushort)..]),
            payload[StepOffset],
            payload[StepOffset + 1],
            payload[HorizontalOffset],
            payload[VerticalOffset]);
        return value.IsValid
            ? value
            : throw new InvalidDataException("A JPX registration has an invalid resolution or offset.");
    }

    /// <summary>Borrows or gathers only the fixed-size CREG payload from a cross-reference.</summary>
    /// <param name="source">The original JPX file containing the referenced ranges.</param>
    /// <param name="reference">The CREF payload already identified as a reference to CREG.</param>
    /// <param name="token">Cancels range validation and assembly.</param>
    /// <returns>The decoded registration.</returns>
    /// <exception cref="InvalidDataException">The fragments do not contain exactly one registration.</exception>
    private static Jpeg2000LayerRegistration ReadReference(ReadOnlySpan<byte> source, ReadOnlySpan<byte> reference, CancellationToken token)
    {
        var payload = Jpeg2000Fragments.Read(source, reference[sizeof(uint)..], token, out var fragments);
        if (fragments.ByteCount == 0)
        {
            return Read(payload);
        }

        if (fragments.ByteCount != PayloadBytes)
        {
            throw new InvalidDataException("The referenced JPX codestream registration has an invalid length.");
        }

        Span<byte> storage = stackalloc byte[PayloadBytes];
        return Read(Jpeg2000Fragments.Copy(source, fragments, storage, token));
    }
}
