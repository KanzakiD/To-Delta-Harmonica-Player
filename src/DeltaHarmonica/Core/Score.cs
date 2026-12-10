namespace DeltaHarmonica.Core;

/// <summary>曲谱里的一个音（单声部）。时间以"拍"为单位，与 BPM 解耦。</summary>
public sealed class ScoreNote
{
    public double StartBeat;
    public double DurationBeat;
    public int Pitch;
    public string? Text;

    public ScoreNote Clone() => new() { StartBeat = StartBeat, DurationBeat = DurationBeat, Pitch = Pitch, Text = Text };
}

public sealed class Score
{
    public string Title = "未命名";
    public double Bpm = 120;
    public int GapMs = 30;
    public int PrepMs = 12;
    public List<ScoreNote> Notes = [];
    public string? SourcePath;
    public string Format = "DHScore/1";
    public string? SourceNote;

    public double TotalBeats
    {
        get
        {
            double t = 0;
            foreach (var n in Notes) t = Math.Max(t, n.StartBeat + n.DurationBeat);
            return t;
        }
    }

    public double BeatMs => 60000.0 / Math.Max(1, Bpm);

    public double TotalMs => TotalBeats * BeatMs;

    public Score Clone()
    {
        var s = new Score
        {
            Title = Title,
            Bpm = Bpm,
            GapMs = GapMs,
            PrepMs = PrepMs,
            SourcePath = SourcePath,
            Format = Format,
            SourceNote = SourceNote,
        };
        foreach (var n in Notes) s.Notes.Add(n.Clone());
        return s;
    }

    /// <summary>按起始拍排序（导入/编辑后统一调用）。</summary>
    public void Sort()
    {
        Notes.Sort((a, b) =>
        {
            var c = a.StartBeat.CompareTo(b.StartBeat);
            return c != 0 ? c : b.Pitch.CompareTo(a.Pitch);
        });
    }
}
