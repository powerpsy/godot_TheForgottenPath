using System.Collections.Generic;
using Godot;

namespace ArannaLike;

/// <summary>
/// Background music: all .ogg in assets/audio/music are discovered, one plays at start
/// with a fade-in, and switching tracks cross-fades to a random track (no immediate repeat).
/// </summary>
public partial class MusicTest : Node
{
    private int _failures;
    private MusicPlayer _music = null!;
    private int _frames;
    private float _maxVolumeDb;
    private readonly List<string> _sequence = new();

    public override void _Ready()
    {
        _music = new MusicPlayer { Name = "MusicPlayer" };
        AddChild(_music);
        Check("tracks discovered", _music.TrackCount == 16);
        Check("a track starts playing at launch", _music.IsPlaying);
        Check("current track set", !string.IsNullOrEmpty(_music.CurrentTrackPath));
        _sequence.Add(_music.CurrentTrackPath ?? "");
    }

    public override void _Process(double delta)
    {
        _frames++;
        if (_frames <= 200)
        {
            var players = _music.GetChildren();
            foreach (Node child in players)
            {
                if (child is AudioStreamPlayer p && p.Playing)
                {
                    _maxVolumeDb = Mathf.Max(_maxVolumeDb, p.VolumeDb);
                }
            }
        }
        if (_frames == 200)
        {
            // Fade-in: the audible track reaches close to the target volume.
            Check($"track faded in (max volume {_maxVolumeDb:0.0} dB)", _maxVolumeDb > -14f);
            // Switch tracks repeatedly and check the shuffle bag: no immediate repeat.
            bool noRepeat = true;
            bool varied = false;
            for (int i = 0; i < 20; i++)
            {
                string before = _music.CurrentTrackPath ?? "";
                _music.Next();
                string after = _music.CurrentTrackPath ?? "";
                _sequence.Add(after);
                if (after == before)
                {
                    noRepeat = false;
                }
                if (after != _sequence[0])
                {
                    varied = true;
                }
            }
            var distinct = new HashSet<string>(_sequence);
            Check("no immediate track repeat", noRepeat);
            Check("tracks are picked at random (varied sequence)", varied);
            Check($"several distinct tracks used ({distinct.Count}/16)", distinct.Count >= 6);
            Check("next track cross-fades", _music.Crossfading);
            GD.Print($"[music] sequence: {string.Join(" , ", _sequence)}");
        }
        if (_frames == 205)
        {
            GD.Print(_failures == 0 ? "[music] OK" : $"[music] FAILED ({_failures})");
            GetTree().Quit(_failures == 0 ? 0 : 1);
        }
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[music] PASS {what}" : $"[music] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
