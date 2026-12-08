// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The settings of a picture parameter set the tests write, coded with variable length codes.</summary>
internal sealed class H264TestPictureParameterSet
{
    /// <summary>The reference indicator of parameter sets.</summary>
    private const int ParameterSetReference = 3;

    /// <summary>The slice group map type that places rectangles over a background.</summary>
    private const int ForegroundMapType = 2;

    /// <summary>The first slice group map type whose groups change from slice to slice.</summary>
    private const int FirstEvolvingMapType = 3;

    /// <summary>The last slice group map type whose groups change from slice to slice.</summary>
    private const int LastEvolvingMapType = 5;

    /// <summary>The slice group map type that names the group of every map unit.</summary>
    private const int ExplicitMapType = 6;

    /// <summary>The bits of weighted_bipred_idc.</summary>
    private const int BidirectionalPredictionBits = 2;

    /// <summary>Gets or sets the number of the set.</summary>
    internal int Identifier { get; set; }

    /// <summary>Gets or sets the number of the sequence parameter set the set names.</summary>
    internal int SequenceParameterSetIdentifier { get; set; }

    /// <summary>Gets or sets a value indicating whether the slice data is arithmetic coded.</summary>
    internal bool ContextAdaptiveBinaryArithmeticCoding { get; set; }

    /// <summary>Gets or sets a value indicating whether P slices carry explicit weights.</summary>
    internal bool WeightedPrediction { get; set; }

    /// <summary>Gets or sets the weighted prediction mode of B slices.</summary>
    internal int WeightedBidirectionalPredictionIndicator { get; set; }

    /// <summary>Gets or sets the default number of references in list 1.</summary>
    internal int DefaultReferenceCountList1 { get; set; } = 1;

    /// <summary>Gets or sets what writes the fields after the redundant picture count flag, or <see langword="null"/> for none.</summary>
    internal Action<H264BitWriter>? Extension { get; set; }

    /// <summary>Gets or sets a value indicating whether slice headers carry the order count of the bottom field of a frame.</summary>
    internal bool BottomFieldOrderPresent { get; set; }

    /// <summary>Gets or sets the number of slice groups, 1 for none.</summary>
    internal int SliceGroupCount { get; set; } = 1;

    /// <summary>Gets or sets the slice group map type from 0 to 6.</summary>
    internal int SliceGroupMapType { get; set; }

    /// <summary>Gets or sets the run lengths of map type 0, minus 1.</summary>
    internal int[] RunLengthsMinusOne { get; init; } = [];

    /// <summary>Gets or sets the top left corners of the rectangles of map type 2.</summary>
    internal int[] TopLeft { get; init; } = [];

    /// <summary>Gets or sets the bottom right corners of the rectangles of map type 2.</summary>
    internal int[] BottomRight { get; init; } = [];

    /// <summary>Gets or sets the change direction flag of map types 3 to 5.</summary>
    internal bool ChangeDirection { get; set; }

    /// <summary>Gets or sets the change rate of map types 3 to 5, minus 1.</summary>
    internal int ChangeRateMinusOne { get; set; }

    /// <summary>Gets or sets the slice group of each map unit of map type 6.</summary>
    internal int[] GroupIdentifiers { get; init; } = [];

    /// <summary>Gets or sets the default number of references in list 0.</summary>
    internal int DefaultReferenceCount { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether the slice headers have deblocking settings.</summary>
    internal bool DeblockingControlPresent { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether intra macroblocks may not predict from inter coded neighbours.</summary>
    internal bool ConstrainedIntraPrediction { get; set; }

    /// <summary>Gets or sets a value indicating whether slice headers carry a redundant picture count.</summary>
    internal bool RedundantPictureCountPresent { get; set; }

    /// <summary>Gets a value indicating whether the slice header carries a slice group change cycle.</summary>
    internal bool HasChangeCycle => SliceGroupCount > 1 && SliceGroupMapType is >= FirstEvolvingMapType and <= LastEvolvingMapType;

    /// <summary>Writes the NAL unit of the set.</summary>
    /// <returns>The NAL unit.</returns>
    internal byte[] Build() => H264TestNetworkAbstractionLayer.Wrap(ParameterSetReference, H264TestNetworkAbstractionLayer.PictureParameterSetType, BuildPayload());

    /// <summary>Writes the payload of the set, with its stop bit and without a NAL unit header.</summary>
    /// <returns>The payload.</returns>
    internal byte[] BuildPayload()
    {
        var bits = new H264BitWriter();
        bits.WriteUnsignedExponentialGolomb((uint)Identifier);
        bits.WriteUnsignedExponentialGolomb((uint)SequenceParameterSetIdentifier);
        bits.WriteFlag(ContextAdaptiveBinaryArithmeticCoding);
        bits.WriteFlag(BottomFieldOrderPresent);
        bits.WriteUnsignedExponentialGolomb((uint)(SliceGroupCount - 1));
        if (SliceGroupCount > 1)
        {
            WriteSliceGroups(bits);
        }

        bits.WriteUnsignedExponentialGolomb((uint)(DefaultReferenceCount - 1));
        bits.WriteUnsignedExponentialGolomb((uint)(DefaultReferenceCountList1 - 1));
        bits.WriteFlag(WeightedPrediction);
        bits.WriteBits((uint)WeightedBidirectionalPredictionIndicator, BidirectionalPredictionBits);
        bits.WriteSignedExponentialGolomb(0);
        bits.WriteSignedExponentialGolomb(0);
        bits.WriteSignedExponentialGolomb(0);
        bits.WriteFlag(DeblockingControlPresent);
        bits.WriteFlag(ConstrainedIntraPrediction);
        bits.WriteFlag(RedundantPictureCountPresent);
        Extension?.Invoke(bits);
        return bits.FinishWithStopBit();
    }

    /// <summary>Writes the slice group syntax.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteSliceGroups(H264BitWriter bits)
    {
        bits.WriteUnsignedExponentialGolomb((uint)SliceGroupMapType);
        switch (SliceGroupMapType)
        {
            case 0:
                {
                    foreach (var run in RunLengthsMinusOne)
                    {
                        bits.WriteUnsignedExponentialGolomb((uint)run);
                    }

                    break;
                }

            case ForegroundMapType:
                {
                    for (var group = 0; group < SliceGroupCount - 1; group++)
                    {
                        bits.WriteUnsignedExponentialGolomb((uint)TopLeft[group]);
                        bits.WriteUnsignedExponentialGolomb((uint)BottomRight[group]);
                    }

                    break;
                }

            case >= FirstEvolvingMapType and <= LastEvolvingMapType:
                {
                    bits.WriteFlag(ChangeDirection);
                    bits.WriteUnsignedExponentialGolomb((uint)ChangeRateMinusOne);
                    break;
                }

            case ExplicitMapType:
                {
                    bits.WriteUnsignedExponentialGolomb((uint)(GroupIdentifiers.Length - 1));
                    var identifierBits = (int)Math.Ceiling(Math.Log2(SliceGroupCount));
                    foreach (var identifier in GroupIdentifiers)
                    {
                        bits.WriteBits((uint)identifier, identifierBits);
                    }

                    break;
                }

            default:
                {
                    break;
                }
        }
    }
}
