using System.Text;

namespace DeltaHarmonica.Core;

public sealed class MidiNoteRaw
{
    public int Pitch;
    public double StartMs;
    public double EndMs;
    public int Channel;
    public int Velocity;
}

public sealed class MidiTrackInfo
{
    public int Index;
    public string Name = "";
    public List<MidiNoteRaw> Notes { get; } = [];
    public int NoteCount => Notes.Count;
    public int MinPitch { get; set; }
    public int MaxPitch { get; set; }
    public double AvgDurationMs { get; set; }

    public override string ToString() =>
        $"{Index}: {Name} · {NoteCount} 音 · {HarmonicaMap.NoteName(MinPitch)}–{HarmonicaMap.NoteName(MaxPitch)}";
}

/// <summary>最小化的标准 MIDI 文件（SMF）读取器：只取 note/tempo/name，够用且没有第三方依赖。</summary>
public sealed class MidiSong
{
    public int Format;
    public int Division;
    public List<MidiTrackInfo> Tracks { get; } = [];
    public double DurationMs { get; set; }
    public double InitialBpm { get; set; } = 120;

    private readonly List<(long Tick, double UsPerQuarter)> _tempos = [];

    public static MidiSong Load(string path)
    {
        var data = File.ReadAllBytes(path);
        return Parse(data);
    }

    public static MidiSong Parse(byte[] data)
    {
        if (data.Length < 14) throw new InvalidDataException("文件太小，不是 MIDI");
        if (Encoding.ASCII.GetString(data, 0, 4) != "MThd") throw new InvalidDataException("缺少 MThd 头，不是标准 MIDI 文件");

        var song = new MidiSong
        {
            Format = (data[8] << 8) | data[9],
        };
        var ntracks = (data[10] << 8) | data[11];
        var division = (data[12] << 8) | data[13];
        if ((division & 0x8000) != 0) throw new InvalidDataException("不支持 SMPTE 时间格式的 MIDI");
        song.Division = division == 0 ? 480 : division;

        var pos = 14;
        for (var t = 0; t < ntracks && pos + 8 <= data.Length; t++)
        {
            if (Encoding.ASCII.GetString(data, pos, 4) != "MTrk")
            {
                // 跳过无法识别的块
                pos += 4;
                continue;
            }
            var len = (data[pos + 4] << 24) | (data[pos + 5] << 16) | (data[pos + 6] << 8) | data[pos + 7];
            var start = pos + 8;
            var end = Math.Min(data.Length, start + len);
            song.ParseTrack(song, data, start, end, t);
            pos = start + len;
        }

        song._tempos.Sort((a, b) => a.Tick.CompareTo(b.Tick));
        song.InitialBpm = song._tempos.Count > 0 ? 60_000_000.0 / song._tempos[0].UsPerQuarter : 120;

        foreach (var track in song.Tracks)
        {
            track.Notes.Sort((a, b) => a.StartMs.CompareTo(b.StartMs));
            if (track.Notes.Count > 0)
            {
                track.MinPitch = track.Notes.Min(n => n.Pitch);
                track.MaxPitch = track.Notes.Max(n => n.Pitch);
                track.AvgDurationMs = track.Notes.Average(n => n.EndMs - n.StartMs);
            }
        }

        song.DurationMs = song.Tracks.Count == 0 ? 0 : song.Tracks.Max(t => t.Notes.Count == 0 ? 0 : t.Notes.Max(n => n.EndMs));
        return song;
    }

    private void ParseTrack(MidiSong song, byte[] data, int pos, int end, int trackIndex)
    {
        var track = new MidiTrackInfo { Index = trackIndex };
        song.Tracks.Add(track);

        var tick = 0L;
        var runningStatus = 0;
        var open = new Dictionary<(int ch, int pitch), long>();

        while (pos < end)
        {
            var delta = ReadVarInt(data, ref pos, end);
            tick += delta;
            if (pos >= end) break;

            var status = (int)data[pos];
            if (status < 0x80)
            {
                status = runningStatus; // running status：省略 status 字节
            }
            else
            {
                pos++;
                runningStatus = status;
            }

            var type = status & 0xF0;
            var channel = status & 0x0F;

            switch (type)
            {
                case 0x80:
                case 0x90:
                {
                    if (pos + 1 >= end) return;
                    var pitch = data[pos];
                    var vel = data[pos + 1];
                    pos += 2;

                    if (type == 0x90 && vel > 0)
                    {
                        open[(channel, pitch)] = tick;
                    }
                    else
                    {
                        if (open.Remove((channel, pitch), out var startTick))
                        {
                            track.Notes.Add(new MidiNoteRaw
                            {
                                Pitch = pitch,
                                StartMs = TickToMs(startTick),
                                EndMs = TickToMs(tick),
                                Channel = channel,
                                Velocity = vel,
                            });
                        }
                    }
                    break;
                }
                case 0xA0:
                case 0xB0:
                case 0xE0:
                    pos += 2;
                    break;
                case 0xC0:
                case 0xD0:
                    pos += 1;
                    break;
                case 0xF0:
                {
                    if (status == 0xFF)
                    {
                        var metaType = data[pos];
                        pos++;
                        var len = (int)ReadVarInt(data, ref pos, end);
                        var lenStart = pos;
                        if (metaType == 0x51 && len >= 3)
                        {
                            var us = (data[lenStart] << 16) | (data[lenStart + 1] << 8) | data[lenStart + 2];
                            song._tempos.Add((tick, us));
                        }
                        else if (metaType == 0x03 && len > 0)
                        {
                            track.Name = Encoding.UTF8.GetString(data, lenStart, Math.Min(len, end - lenStart)).Trim('\0', ' ');
                        }
                        else if (metaType == 0x2F)
                        {
                            return;
                        }
                        pos += len;
                    }
                    else if (status == 0xF0 || status == 0xF7)
                    {
                        var len = (int)ReadVarInt(data, ref pos, end);
                        pos += len;
                    }
                    else
                    {
                        pos++;
                    }
                    break;
                }
                default:
                    pos++;
                    break;
            }
        }

        // 没收尾的音（缺 Note Off）：按曲末或下一个事件结束
        foreach (var ((ch, pitch), startTick) in open)
        {
            track.Notes.Add(new MidiNoteRaw
            {
                Pitch = pitch,
                StartMs = TickToMs(startTick),
                EndMs = TickToMs(tick),
                Channel = ch,
            });
        }
    }

    private double TickToMs(long tick)
    {
        if (_tempos.Count == 0) return tick * 500000.0 / Division / 1000.0;

        var ms = 0.0;
        var prevTick = 0L;
        var us = 500000.0;
        foreach (var (t, usPerQuarter) in _tempos)
        {
            if (t > tick) break;
            if (t > prevTick)
            {
                ms += (t - prevTick) * us / Division / 1000.0;
                prevTick = t;
            }
            us = usPerQuarter;
        }
        ms += (tick - prevTick) * us / Division / 1000.0;
        return ms;
    }

    private static long ReadVarInt(byte[] data, ref int pos, int end)
    {
        long value = 0;
        var count = 0;
        while (pos < end && count < 5)
        {
            var b = data[pos++];
            value = (value << 7) | (uint)(b & 0x7F);
            count++;
            if ((b & 0x80) == 0) break;
        }
        return value;
    }

    /// <summary>选出"像主旋律"的音轨：音数多、音域不太离谱、不是鼓轨。</summary>
    public int SuggestTrack()
    {
        var best = -1;
        var bestScore = -1.0;
        for (var i = 0; i < Tracks.Count; i++)
        {
            var t = Tracks[i];
            if (t.NoteCount == 0) continue;
            var score = (double)t.NoteCount;
            if (t.Notes.All(n => n.Channel == 9)) score = -1;                 // 打击乐
            if (t.MaxPitch - t.MinPitch <= 24) score *= 1.15;                 // 音域集中更像旋律
            if (t.NoteCount > 3000) score *= 0.5;
            if (score > bestScore) { bestScore = score; best = i; }
        }
        return best < 0 ? 0 : best;
    }
}

public static class MidiImporter
{
    public sealed class Result
    {
        public required Score Score { get; init; }
        public List<string> Warnings { get; } = [];
    }

    /// <summary>
    /// 把一条音轨拉成单声部旋律，再换算成"拍"。
    /// 与社区项目一致的处理：同一起音取最高音，重叠处截断到后一个起音（游戏一次只能一个音）。
    /// </summary>
    public static Result Import(MidiSong song, int trackIndex, double? bpmOverride = null, int gapMs = 30, int transpose = 0)
    {
        var warnings = new List<string>();
        var bpm = bpmOverride ?? Math.Round(song.InitialBpm, 0);
        if (bpm < 20 || bpm > 600)
        {
            bpm = 120;
            warnings.Add("MIDI 速度异常，改为 120 BPM");
        }

        if (song.Tracks.Count == 0) throw new InvalidDataException("没有音轨");
        var track = song.Tracks[Math.Clamp(trackIndex, 0, song.Tracks.Count - 1)];
        var raw = track.Notes.Where(n => n.Channel != 9).ToList();
        if (raw.Count == 0) throw new InvalidDataException("所选音轨没有音符（或只有打击乐）");

        raw.Sort((a, b) =>
        {
            var c = a.StartMs.CompareTo(b.StartMs);
            if (c != 0) return c;
            c = b.Pitch.CompareTo(a.Pitch);       // 同起音：高音优先
            return c != 0 ? c : b.EndMs.CompareTo(a.EndMs);
        });

        // 单声部收敛
        var mono = new List<MidiNoteRaw>();
        foreach (var n in raw)
        {
            if (mono.Count == 0) { mono.Add(Copy(n)); continue; }
            var cur = mono[^1];
            if (n.StartMs < cur.StartMs + 0.5)
            {
                continue; // 同起音的和弦，保留已经放进去的最高音
            }
            if (n.StartMs < cur.EndMs)
            {
                cur.EndMs = n.StartMs; // 重叠 → 截断前一个
            }
            mono.Add(Copy(n));
        }

        var dropped = 0;
        var foldedCount = 0;
        var beatsPerMs = bpm / 60000.0;

        var score = new Score
        {
            Title = string.IsNullOrWhiteSpace(track.Name) ? $"MIDI 音轨 {track.Index}" : track.Name,
            Bpm = bpm,
            GapMs = gapMs,
            Format = "MIDI",
        };

        foreach (var n in mono)
        {
            var durationMs = n.EndMs - n.StartMs;
            if (durationMs < 50) { dropped++; continue; }

            var pitch = n.Pitch + transpose;
            if (!HarmonicaMap.IsPlayable(pitch))
            {
                var folded = HarmonicaMap.FoldOctave(pitch);
                if (folded == 0) { dropped++; continue; }
                pitch = folded;
                foldedCount++;
            }

            score.Notes.Add(new ScoreNote
            {
                StartBeat = n.StartMs * beatsPerMs,
                DurationBeat = Math.Max(0.02, durationMs * beatsPerMs),
                Pitch = pitch,
            });
        }

        score.Sort();
        score.GapMs = gapMs;

        if (dropped > 0) warnings.Add($"{dropped} 个音太短或无法映射，已舍弃");
        if (foldedCount > 0) warnings.Add($"{foldedCount} 个音超出可吹音域，已按八度折叠");
        if (transpose != 0) warnings.Add($"已整体移调 {transpose:+0;-0} 半音");
        if (score.Notes.Count == 0) warnings.Add("导入后没有任何可演奏的音");

        var result = new Result { Score = score };
        result.Warnings.AddRange(warnings);
        return result;
    }

    private static MidiNoteRaw Copy(MidiNoteRaw n) => new()
    {
        Pitch = n.Pitch,
        StartMs = n.StartMs,
        EndMs = n.EndMs,
        Channel = n.Channel,
        Velocity = n.Velocity,
    };
}
