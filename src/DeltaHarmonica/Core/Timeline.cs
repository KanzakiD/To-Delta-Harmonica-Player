namespace DeltaHarmonica.Core;

/// <summary>一个可演奏的音：按下时刻、按住时长、音高、按法。时间单位毫秒。</summary>
public sealed class PlayNote
{
    public int Index;
    public double StartMs;
    public double DurationMs;
    public double HoldMs;
    public int Pitch;
    public required HarmonicaMap.Fingering Fingering;

    public double EndMs => StartMs + HoldMs;
    public double SlotEndMs => StartMs + DurationMs;
    public double EndWithTailMs => StartMs + HoldMs + Timeline.ReleaseTailMs;
}

public sealed class TimelineResult
{
    public List<PlayNote> Notes { get; } = [];
    public List<string> Warnings { get; } = [];
    public double TotalMs { get; set; }
    public int TooShortCount { get; set; }
}

/// <summary>
/// 把"拍"换算成真实时间，并生成与游戏内一致的按下/松开时刻。
///
/// 规则（来自游戏实测与多个社区项目一致的口径）：
///   每个音占用"谱面时值"这段时间；这段时间末尾要预留一个 gap 让游戏能重新起音；
///   另外还要留 12ms 的按键准备量（游戏从按键到发声有极小的延迟）。
///   所以：按住时长 = 时值 − gap − 12ms，且不低于 40ms（否则游戏会吞音）。
/// 试听与游戏演奏共用同一份时间轴，所以"听到的"就是"游戏里会吹出来的"。
/// </summary>
public static class Timeline
{
    public const double MinHoldMs = 40;
    public const double ReleaseTailMs = 35;

    public static TimelineResult Build(Score score, FingeringResult fingering)
    {
        var result = new TimelineResult();
        var beatMs = score.BeatMs;
        var gap = score.GapMs;
        var prep = score.PrepMs;

        foreach (var fn in fingering.Notes)
        {
            var dur = fn.Note.DurationBeat * beatMs;
            var hold = dur - gap - prep;
            if (hold < MinHoldMs)
            {
                hold = MinHoldMs;
                result.TooShortCount++;
            }

            result.Notes.Add(new PlayNote
            {
                Index = result.Notes.Count,
                StartMs = fn.Note.StartBeat * beatMs,
                DurationMs = dur,
                HoldMs = hold,
                Pitch = fn.Fingering.Pitch,
                Fingering = fn.Fingering,
            });
        }

        // 单声部：若按住时长越过了下一个音的起音点，截断（游戏里本来也只能同时发一个音）
        for (var i = 0; i < result.Notes.Count - 1; i++)
        {
            var cur = result.Notes[i];
            var next = result.Notes[i + 1];
            if (cur.EndMs > next.StartMs - 1)
            {
                var trimmed = next.StartMs - 1;
                if (trimmed - cur.StartMs >= MinHoldMs)
                {
                    cur.HoldMs = trimmed - cur.StartMs;
                    result.Warnings.Add($"第 {i + 1} 音与下一音重叠，已截短到 {cur.HoldMs:0}ms");
                }
            }
        }

        result.TotalMs = result.Notes.Count == 0
            ? 0
            : result.Notes.Max(n => Math.Max(n.SlotEndMs, n.EndWithTailMs));

        if (result.TooShortCount > 0)
        {
            result.Warnings.Add(
                $"{result.TooShortCount} 个音的时值太小（扣除 gap 与 12ms 准备后不足 {MinHoldMs:0}ms），已按最短 {MinHoldMs:0}ms 按住；" +
                "建议减小音间隔或降低 BPM");
        }

        return result;
    }

    /// <summary>二分查找当前正在发声（含按住尾音）的音。</summary>
    public static int IndexAt(IReadOnlyList<PlayNote> notes, double ms)
    {
        var lo = 0;
        var hi = notes.Count - 1;
        var found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (notes[mid].StartMs <= ms)
            {
                found = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return found;
    }
}
