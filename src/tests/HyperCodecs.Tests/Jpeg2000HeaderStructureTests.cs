// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks small JPEG 2000 header structures that are awkward to reach through whole files.</summary>
public sealed class Jpeg2000HeaderStructureTests
{
    /// <summary>The bytes before the method data in a colour specification.</summary>
    private const int HeaderBytes = 3;

    /// <summary>The length of an embedded ICC profile used by the colour tests.</summary>
    private const int ProfileBytes = 140;

    /// <summary>The restricted ICC method code.</summary>
    private const byte RestrictedIcc = 2;

    /// <summary>The any-ICC method code.</summary>
    private const byte AnyIcc = 3;

    /// <summary>The vendor method code.</summary>
    private const byte Vendor = 4;

    /// <summary>The parameterized method code.</summary>
    private const byte Parameterized = 5;

    /// <summary>The length of the H.273 parameters.</summary>
    private const int ParameterBytes = 7;

    /// <summary>The length of a vendor UUID.</summary>
    private const int UuidBytes = 16;

    /// <summary>The identifier of the first fragment in the fragment tests.</summary>
    private const byte FirstIdentifier = 5;

    /// <summary>The last fragment number declared by the first fragment.</summary>
    private const int LastFragment = 1;

    /// <summary>The number of parameter bytes in a consistent fragment.</summary>
    private const int FragmentParameters = 2;

    /// <summary>The length of a plane-count test image.</summary>
    private const int Width = 3;

    /// <summary>The height of a plane-count test image.</summary>
    private const int Height = 2;

    /// <summary>The number of planes in the plane-count test image.</summary>
    private const int Planes = 2;

    /// <summary>The expected sample count of the plane-count test image.</summary>
    private const int SampleTotal = Width * Height * Planes;

    /// <summary>The number of bytes of the file the cross-reference points into.</summary>
    private const int FileBytes = 4;

    /// <summary>The number of bytes the cross-reference selects.</summary>
    private const int SelectedBytes = 3;

    /// <summary>The length of one fragment list entry.</summary>
    private const int EntryBytes = 14;

    /// <summary>The length of a box header.</summary>
    private const int BoxHeaderBytes = 8;

    /// <summary>Checks which colour methods each wrapper kind recognises.</summary>
    /// <param name="method">The colour method code.</param>
    /// <param name="jpx">Whether JPX methods are in scope.</param>
    /// <param name="jph">Whether JPH methods are in scope.</param>
    /// <param name="recognised">Whether the method is kept.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AnyIcc, false, false, false)]
    [Arguments(AnyIcc, true, false, true)]
    [Arguments(AnyIcc, false, true, true)]
    [Arguments(Vendor, false, false, false)]
    [Arguments(Vendor, true, false, true)]
    [Arguments(Parameterized, false, false, false)]
    [Arguments(Parameterized, false, true, true)]
    [Arguments(RestrictedIcc, false, false, true)]
    [Arguments((byte)9, true, true, false)]
    public async Task Read_MethodOutsideScope_IsIgnored(byte method, bool jpx, bool jph, bool recognised)
    {
        var box = CreateBox(method);

        var specification = Jpeg2000ColorSpecification.Read(box, jpx, jph);

        await Assert.That(specification.Method != Jpeg2000ColorMethod.None).IsEqualTo(recognised);
    }

    /// <summary>Checks that method-specific views are empty for another method.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Properties_OtherMethod_AreEmpty()
    {
        var specification = Jpeg2000ColorSpecification.Read(CreateBox(AnyIcc), true, false);
        var parameterized = Jpeg2000ColorSpecification.Read(CreateBox(Parameterized), false, true);
        var enumerated = Jpeg2000ColorSpecification.Read([1, 0, 1, 0, 0, 0, 0x10], false, false);
        var otherEmpty = specification.EnumeratedParameters.IsEmpty && specification.VendorData.IsEmpty && parameterized.IccProfile.IsEmpty && enumerated.EnumeratedParameters.IsEmpty;
        var otherParameters = specification.Parameters is null && parameterized.Parameters is not null;

        await Assert.That(otherEmpty).IsTrue();
        await Assert.That(otherParameters).IsTrue();
    }

    /// <summary>Rejects component planes that are empty or too large for one buffer.</summary>
    /// <param name="width">The plane width.</param>
    /// <param name="height">The plane height.</param>
    /// <param name="components">The plane count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 1, 1)]
    [Arguments(1, 0, 1)]
    [Arguments(1, 1, 0)]
    [Arguments(int.MaxValue, 1, 1)]
    public async Task SampleCount_InvalidPlanes_Throws(int width, int height, int components)
    {
        var information = new Jpeg2000ComponentInformation(new(width, height), components);

        await Assert.That(() => information.SampleCount).Throws<InvalidDataException>();
    }

    /// <summary>Counts the samples of valid planes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SampleCount_ValidPlanes_MultipliesTheDimensions()
    {
        var information = new Jpeg2000ComponentInformation(new(Width, Height), Planes);

        await Assert.That(information.SampleCount).IsEqualTo(SampleTotal);
    }

    /// <summary>Rejects a component marker that holds only its component index.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Add_MarkerWithoutBody_Throws()
    {
        var offsets = default(Jpeg2000ComponentOffsets);

        await Assert.That(() => offsets.Add([0], 0, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects later fragments that disagree with the first fragment or run past its declared last index.</summary>
    /// <param name="sequence">The fragment number.</param>
    /// <param name="identifier">The identifier of this fragment.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 6)]
    [Arguments(2, 5)]
    public async Task ReadFragment_InconsistentLaterFragment_Throws(int sequence, int identifier)
    {
        byte[] payload = [0, (byte)sequence, FirstIdentifier, 0];
        var format = (int)FirstIdentifier;
        var finalIndex = LastFragment;

        await Assert.That(() => ReadFragment(payload, sequence, identifier, ref format, ref finalIndex)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts a consistent later fragment and returns its parameter bytes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadFragment_ConsistentLaterFragment_ReturnsParameters()
    {
        var format = (int)FirstIdentifier;
        var finalIndex = LastFragment;

        var length = ReadFragment([0, 1, FirstIdentifier, 0x07, 0x08], 1, FirstIdentifier, ref format, ref finalIndex);

        await Assert.That(length).IsEqualTo(FragmentParameters);
    }

    /// <summary>Rejects an addition that would overflow the stored scratch length.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AddLength_Overflow_Throws()
    {
        await Assert.That(Jpeg2000CrossReferences.AddLength(1, 1)).IsEqualTo(FragmentParameters);
        await Assert.That(static () => Jpeg2000CrossReferences.AddLength(int.MaxValue, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Resolves each presentation box type and ignores other types.</summary>
    /// <param name="type">The referenced box type.</param>
    /// <param name="used">Whether the image uses the referenced box.</param>
    /// <param name="token">Cancels resolving.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x63677270U, true)]
    [Arguments(0x636F6C72U, true)]
    [Arguments(0x63646566U, true)]
    [Arguments(0x6F706374U, true)]
    [Arguments(0x63726567U, true)]
    [Arguments(0x70636C72U, true)]
    [Arguments(0x636D6170U, true)]
    [Arguments(0x66726565U, false)]
    public async Task Resolve_ReferencedType_IsKeptOnlyForPresentationBoxes(uint type, bool used, CancellationToken token)
    {
        byte[] source = [1, 2, 3, 4];
        var reference = CreateReference(type);

        var length = Jpeg2000CrossReferences.Resolve(source, reference, [], token, out var resolved, out var scratch).Length;

        await Assert.That(resolved).IsEqualTo(used ? type : 0U);
        await Assert.That(length).IsEqualTo(used ? SelectedBytes : 0);
        await Assert.That(scratch).IsEqualTo(0);
    }

    /// <summary>Rejects a reference to another reference.</summary>
    /// <param name="token">Cancels resolving.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Resolve_ReferenceToReference_Throws(CancellationToken token)
    {
        var reference = CreateReference(Jpeg2000CrossReferences.BoxType);

        await Assert.That(() => Resolve(reference, token)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a collection fragment and returns the parameter byte count.</summary>
    /// <param name="payload">The marker payload.</param>
    /// <param name="sequence">The next expected fragment number.</param>
    /// <param name="identifier">The identifier of this fragment.</param>
    /// <param name="format">The identifier of the first fragment.</param>
    /// <param name="finalIndex">The last fragment number.</param>
    /// <returns>The number of parameter bytes.</returns>
    private static int ReadFragment(byte[] payload, int sequence, int identifier, ref int format, ref int finalIndex) =>
        Jpeg2000DecorrelationSeries.ReadFragment(payload, Jpeg2000DecorrelationMarkers.Collection, sequence, identifier, ref format, ref finalIndex).Length;

    /// <summary>Resolves a reference against a four-byte file.</summary>
    /// <param name="reference">The reference payload.</param>
    /// <param name="token">Cancels resolving.</param>
    /// <returns>The resolved payload length.</returns>
    private static int Resolve(byte[] reference, CancellationToken token) =>
        Jpeg2000CrossReferences.Resolve(new byte[FileBytes], reference, [], token, out _, out _).Length;

    /// <summary>Builds a colour specification with a method and enough data for any method.</summary>
    /// <param name="method">The method code.</param>
    /// <returns>The payload.</returns>
    private static byte[] CreateBox(byte method)
    {
        var box = new byte[HeaderBytes + Math.Max(ProfileBytes, ParameterBytes + UuidBytes)];
        box[0] = method;
        if (method == Parameterized)
        {
            return box[..(HeaderBytes + ParameterBytes)];
        }

        BinaryPrimitives.WriteUInt32BigEndian(box.AsSpan(HeaderBytes), ProfileBytes);
        return method is AnyIcc or RestrictedIcc ? box[..(HeaderBytes + ProfileBytes)] : box;
    }

    /// <summary>Builds a cross-reference payload that targets the first three bytes of the file.</summary>
    /// <param name="type">The target box type.</param>
    /// <returns>The payload.</returns>
    private static byte[] CreateReference(uint type)
    {
        var reference = new byte[sizeof(uint) + BoxHeaderBytes + sizeof(ushort) + EntryBytes];
        BinaryPrimitives.WriteUInt32BigEndian(reference, type);
        BinaryPrimitives.WriteUInt32BigEndian(reference.AsSpan(sizeof(uint)), BoxHeaderBytes + sizeof(ushort) + EntryBytes);
        "flst"u8.CopyTo(reference.AsSpan(sizeof(uint) + sizeof(uint)));
        const int Entries = sizeof(uint) + BoxHeaderBytes;
        reference[Entries + 1] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(reference.AsSpan(Entries + sizeof(ushort) + sizeof(ulong)), SelectedBytes);
        return reference;
    }
}
