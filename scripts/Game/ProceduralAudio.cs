using System;
using System.IO;
using Godot;

namespace ArannaLike;

/// <summary>
/// Procedural combat sounds: tiny one-shot WAVs synthesised in memory at startup.
/// No asset files, no licensing question, works offline.
/// </summary>
public sealed class ProceduralAudio
{
    private readonly AudioStreamPlayer _player;
    private readonly AudioStreamWav _hitSound;

    public ProceduralAudio(Node parent, string bus = "Master", float volumeDb = -6f)
    {
        _hitSound = BuildHitWav();
        _player = new AudioStreamPlayer
        {
            Name = "HitSfx",
            Stream = _hitSound,
            Bus = bus,
            VolumeDb = volumeDb,
        };
        parent.AddChild(_player);
    }

    public void PlayHit()
    {
        if (_player.Stream != null)
        {
            _player.Play();
        }
    }

    /// <summary>Short 16-bit PCM noise burst with a fast exponential decay: a "thud".</summary>
    private static AudioStreamWav BuildHitWav()
    {
        const int sampleRate = 22050;
        const int samples = (int)(sampleRate * 0.14f);
        var data = new byte[samples * 2];

        uint state = 0x1234567u;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)sampleRate;
            // Deterministic pseudo-random noise for a crisp transient.
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            float noise = (state & 0xFFFF) / 32767.5f - 1f;
            float envelope = MathF.Exp(-t * 34f);
            // Mix a low thump and noise so it reads as a melee impact.
            float body = MathF.Sin(2f * MathF.PI * 110f * t) * 0.55f;
            float sample = (noise * 0.45f + body) * envelope * 0.8f;
            short pcm = (short)(Math.Clamp(sample, -1f, 1f) * short.MaxValue);
            data[i * 2] = (byte)(pcm & 0xFF);
            data[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
        }

        var wav = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Stereo = false,
            Data = data,
        };
        return wav;
    }
}
