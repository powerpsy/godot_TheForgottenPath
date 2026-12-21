using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ArannaLike;

/// <summary>
/// Background music: plays every .ogg found in res://assets/audio/music in a random order
/// (shuffled bag, no immediate repeat), chaining tracks with a cross-fade. Started when
/// the game launches (Main).
/// </summary>
public sealed partial class MusicPlayer : Node
{
    private const string MusicDir = "res://assets/audio/music";
    private const float BaseDb = -10f;
    private const float FadeInSeconds = 2.5f;
    private const float FadeOutSeconds = 2.0f;

    private readonly List<string> _tracks = new();
    private readonly List<int> _order = new();
    private readonly Random _random = new();
    private AudioStreamPlayer _current = null!;
    private AudioStreamPlayer _next = null!;
    private Tween? _fade;
    private int _orderIndex;
    private int _currentTrack = -1;

    public bool Crossfading => _fade != null && _fade.IsRunning() && _next.Playing;

    /// <summary>Number of .ogg tracks discovered in the music directory.</summary>
    public int TrackCount => _tracks.Count;

    /// <summary>Path of the track currently playing (null before start).</summary>
    public string? CurrentTrackPath => _currentTrack >= 0 && _currentTrack < _tracks.Count ? _tracks[_currentTrack] : null;

    public bool IsPlaying => _current != null && _current.Playing;

    /// <summary>Plays the next random track with a cross-fade (also used when a track finishes).</summary>
    public void Next() => PlayNextTrack();

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        CollectTracks();
        if (_tracks.Count == 0)
        {
            GD.Print("[music] no track found in " + MusicDir);
            return;
        }
        _current = new AudioStreamPlayer { Name = "TrackA", Bus = "Master", VolumeDb = -80f };
        _next = new AudioStreamPlayer { Name = "TrackB", Bus = "Master", VolumeDb = -80f };
        AddChild(_current);
        AddChild(_next);
        // Finished fires when a track ends: start the next one and cross-fade to it.
        _current.Finished += OnTrackFinished;
        _next.Finished += OnTrackFinished;
        PlayNextTrack();
    }

    private void CollectTracks()
    {
        using var dir = DirAccess.Open(MusicDir);
        if (dir == null)
        {
            return;
        }
        var names = new List<string>();
        foreach (string name in dir.GetFiles())
        {
            // Only .ogg files (the loop/next logic is driven by the player's Finished signal).
            if (name.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
            {
                names.Add(name);
            }
        }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        _tracks.AddRange(names.Select(name => $"{MusicDir}/{name}"));
        Reshuffle();
    }

    private void Reshuffle()
    {
        _order.Clear();
        for (int i = 0; i < _tracks.Count; i++)
        {
            _order.Add(i);
        }
        // Fisher-Yates, then make sure the first of the new bag is not the track that just played.
        for (int i = _order.Count - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (_order[i], _order[j]) = (_order[j], _order[i]);
        }
        if (_order.Count > 1 && _order[0] == _currentTrack)
        {
            (_order[0], _order[1]) = (_order[1], _order[0]);
        }
        _orderIndex = 0;
    }

    private int NextIndex()
    {
        if (_orderIndex >= _order.Count)
        {
            Reshuffle();
        }
        int index = _order[_orderIndex++];
        _currentTrack = index;
        return index;
    }

    private void PlayNextTrack()
    {
        int index = NextIndex();
        PlayTrack(index);
    }

    private void PlayTrack(int index)
    {
        var stream = GD.Load<AudioStream>(_tracks[index]);
        if (stream == null)
        {
            return;
        }
        // One track at a time: the incoming track starts silent and fades in while the
        // outgoing one fades out (cross-fade over the first seconds of the new track).
        (_current, _next) = (_next, _current);
        _current.Stream = stream;
        _current.VolumeDb = -80f;
        _current.Play();

        _fade?.Kill();
        _fade = CreateTween();
        _fade.SetParallel(true);
        _fade.TweenProperty(_current, "volume_db", BaseDb, FadeInSeconds);
        _fade.TweenProperty(_next, "volume_db", -80f, FadeOutSeconds);
        _fade.Chain().TweenCallback(Callable.From(() => _next.Stop()));
    }

    private void OnTrackFinished()
    {
        PlayNextTrack();
    }
}
