// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using HyperCodecs.Platform.Video.MediaFoundation;
using NativeCom = HyperCodecs.Platform.Video.MediaFoundation.Com;

namespace HyperCodecs.Tests;

/// <summary>Checks the thin wrappers over Media Foundation attributes, samples and buffers with the objects Media Foundation makes.</summary>
public sealed class ComTests
{
    /// <summary>The value of the 32 bit attribute.</summary>
    private const uint SmallValue = 0xCAFE;

    /// <summary>The value of the 64 bit attribute.</summary>
    private const ulong LargeValue = 0x1234_5678_9ABC_DEF0;

    /// <summary>The time of the sample, in 100 nanosecond units.</summary>
    private const long SampleTime = 12_345;

    /// <summary>The duration of the sample, in 100 nanosecond units.</summary>
    private const long SampleDuration = 40;

    /// <summary>An attribute no media type has until it is set.</summary>
    private static readonly Guid Key = new("5d3b0c8a-0d2c-4a49-9a4b-3c2d6c1f0e11");

    /// <summary>An attribute that holds a 32 bit number once it is set.</summary>
    private static readonly Guid SmallKey = new("6e4c1d9b-1e3d-4b5a-8b5c-4d3e7d2a1f22");

    /// <summary>An attribute that holds a 64 bit number once it is set.</summary>
    private static readonly Guid LargeKey = new("7f5d2eac-2f4e-4c6b-9c6d-5e4f8e3b2a33");

    /// <summary>A value of a GUID attribute.</summary>
    private static readonly Guid Value = new("a2f5b0c3-6a3e-4f7d-8d3a-1c0e2f9b7d55");

    /// <summary>Attributes that are not set are reported missing, and attributes that are set are read back.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryGet_MissingAndSetAttributes_ReportMissingOrTheValue()
    {
        using var media = new MediaFoundationScope();
        var missing = ReadAttributes(setFirst: false);
        var present = ReadAttributes(setFirst: true);

        await Assert.That(missing.Guid).IsFalse();
        await Assert.That(missing.UInt32).IsFalse();
        await Assert.That(missing.UInt64).IsFalse();
        await Assert.That(missing.GuidValue).IsEqualTo(Guid.Empty);
        await Assert.That(missing.UInt32Value).IsEqualTo(0U);
        await Assert.That(missing.UInt64Value).IsEqualTo(0UL);
        await Assert.That(present.Guid).IsTrue();
        await Assert.That(present.UInt32).IsTrue();
        await Assert.That(present.UInt64).IsTrue();
        await Assert.That(present.GuidValue).IsEqualTo(Value);
        await Assert.That(present.UInt32Value).IsEqualTo(SmallValue);
        await Assert.That(present.UInt64Value).IsEqualTo(LargeValue);
    }

    /// <summary>A sample with no time gives 0, and a sample that was given a time gives it back.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GetTime_SampleWithAndWithoutATime_GivesZeroOrTheTime()
    {
        using var media = new MediaFoundationScope();
        var (before, after) = ReadTimes();

        await Assert.That(before).IsEqualTo(0);
        await Assert.That(after).IsEqualTo(SampleTime);
    }

    /// <summary>Sets and reads attributes of a media type.</summary>
    /// <param name="setFirst">Whether to set the attributes before reading them.</param>
    /// <returns>What was found.</returns>
    private static AttributeReadings ReadAttributes(bool setFirst)
    {
        unsafe
        {
            void* type;
            _ = NativeMethods.MediaFoundationCreateMediaType(&type);
            using ComHandle handle = new(type);
            if (setFirst)
            {
                _ = NativeCom.SetGuid(type, Key, Value);
                _ = NativeCom.SetUInt32(type, SmallKey, SmallValue);
                _ = NativeCom.SetUInt64(type, LargeKey, LargeValue);
            }

            var guid = NativeCom.TryGetGuid(type, Key, out var guidValue);
            var small = NativeCom.TryGetUInt32(type, SmallKey, out var smallValue);
            var large = NativeCom.TryGetUInt64(type, LargeKey, out var largeValue);
            return new(guid, small, large, guidValue, smallValue, largeValue);
        }
    }

    /// <summary>Reads the time of a new sample, then gives the sample a time and reads it again.</summary>
    /// <returns>The time before and after.</returns>
    private static (long Before, long After) ReadTimes()
    {
        unsafe
        {
            void* sample;
            _ = NativeMethods.MediaFoundationCreateSample(&sample);
            using ComHandle handle = new(sample);
            var before = NativeCom.GetTime(sample);
            NativeCom.SetTimes(sample, SampleTime, SampleDuration);
            return (before, NativeCom.GetTime(sample));
        }
    }

    /// <summary>What was found when attributes were read.</summary>
    /// <param name="Guid">Whether the GUID attribute was found.</param>
    /// <param name="UInt32">Whether the 32 bit attribute was found.</param>
    /// <param name="UInt64">Whether the 64 bit attribute was found.</param>
    /// <param name="GuidValue">The GUID value.</param>
    /// <param name="UInt32Value">The 32 bit value.</param>
    /// <param name="UInt64Value">The 64 bit value.</param>
    private readonly record struct AttributeReadings(bool Guid, bool UInt32, bool UInt64, Guid GuidValue, uint UInt32Value, ulong UInt64Value);
}
#endif
