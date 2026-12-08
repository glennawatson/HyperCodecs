// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Mp2;
using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged and random layer 1 and 2 data either decodes or fails with an invalid data error, never anything else.</summary>
public sealed class Mp2DecoderFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O3";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The samples a second of the decoders.</summary>
    private const int SampleRate = 44_100;

    /// <summary>The channels of the decoders.</summary>
    private const int Channels = 2;

    /// <summary>The most bytes of a random frame.</summary>
    private const int MostRandomBytes = 1_200;

    /// <summary>The bits of a header that are not the sync word.</summary>
    private const int HeaderFreeBits = 20;

    /// <summary>The bits of the sync word, set in every header.</summary>
    private const uint SyncWord = 0xFFF00000;

    /// <summary>The bytes in a header.</summary>
    private const int HeaderLength = 4;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The seconds a packet lasts, which the decoder does not read.</summary>
    private const double PacketSeconds = 0.026;

    /// <summary>Checks that frames of every kind, with bytes changed and the end cut off, decode or are refused as invalid data.</summary>
    /// <param name="name">The fixture, whose first frames are damaged.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mp2-stereo-44100-192k.mp2")]
    [Arguments("mp2-mono-24000-48k.mp2")]
    [Arguments("mp2-built-joint-44100-384k.mp2")]
    [Arguments("mp2-built-crc-48000-224k.mp2")]
    [Arguments("mp1-stereo-44100-384k.mp1")]
    [Arguments("mp1-joint-32000-256k.mp1")]
    [Arguments("mp1-crc-44100-384k.mp1")]
    [Arguments("mp1-lsf-22050-128k.mp1")]
    public async Task Decode_DamagedFrame_DecodesOrIsInvalidData(string name)
    {
        var path = MpegAudioTestFiles.PathOf(name);
        var file = await File.ReadAllBytesAsync(path);
        _ = Mp3FrameHeader.TryParse(file, out var header);
        var frame = file.AsSpan(0, header.FrameLength).ToArray();
        var changes = Gen.Select(Gen.Int[HeaderLength, frame.Length - 1], Gen.Byte, static (position, value) => new Mp2FuzzChange(position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[HeaderLength, frame.Length], static (edits, length) => new Mp2FuzzDamage(edits, length))
            .Sample(damage => DecodeAll(Damage(frame, damage)), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(frame.Length).IsGreaterThan(HeaderLength);
    }

    /// <summary>Checks that random bytes behind a valid layer 1 or 2 header decode or are refused as invalid data.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RandomBytesBehindAHeader_DecodesOrIsInvalidData()
    {
        var header = Gen.UInt[0, (1U << HeaderFreeBits) - 1];
        var body = Gen.Byte.Array[0, MostRandomBytes];
        Gen.Select(header, body, WithHeader)
            .Sample(DecodeAll, seed: Seed, iter: Cases, threads: 1);
        await Assert.That(WithHeader(0, []).Length).IsEqualTo(HeaderLength);
    }

    /// <summary>Puts a header made from random bits, with the sync word, in front of bytes.</summary>
    /// <param name="free">The bits of the header that are not the sync word.</param>
    /// <param name="body">The bytes behind the header.</param>
    /// <returns>The data.</returns>
    private static byte[] WithHeader(uint free, byte[] body)
    {
        var word = SyncWord | free;
        var data = new byte[HeaderLength + body.Length];
        for (var index = 0; index < HeaderLength; index++)
        {
            data[index] = (byte)(word >> (ByteBits * (HeaderLength - 1 - index)));
        }

        body.CopyTo(data, HeaderLength);
        return data;
    }

    /// <summary>Applies a damage case to a copy of a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="damage">The case.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] frame, Mp2FuzzDamage damage)
    {
        var copy = frame.AsSpan(0, damage.Length).ToArray();
        foreach (var change in damage.Changes)
        {
            if (change.Position < copy.Length)
            {
                copy[change.Position] = change.Value;
            }
        }

        return copy;
    }

    /// <summary>Decodes data twice with the same decoder; only invalid data may be refused.</summary>
    /// <param name="data">The data.</param>
    private static void DecodeAll(byte[] data)
    {
        using var decoder = Mp2Decoder.Create(Mp2TestDecoding.TrackOf(SampleRate, Channels));
        var packet = new MediaPacket();
        var pcm = new PcmBuffer();
        for (var time = 0; time < Channels; time++)
        {
            data.CopyTo(packet.Begin(0, data.Length, time * PacketSeconds, PacketSeconds, true));
            try
            {
                decoder.Decode(packet, pcm);
            }
            catch (InvalidDataException)
            {
                // Refusing damaged data is the contract; any other exception fails the case.
            }
        }
    }

    /// <summary>One byte changed in a damaged frame.</summary>
    /// <param name="Position">The offset of the byte.</param>
    /// <param name="Value">The new value.</param>
    private sealed record Mp2FuzzChange(int Position, byte Value);

    /// <summary>A damaged frame: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record Mp2FuzzDamage(Mp2FuzzChange[] Changes, int Length);
}
