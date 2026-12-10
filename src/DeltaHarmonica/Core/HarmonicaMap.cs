namespace DeltaHarmonica.Core;

/// <summary>
/// 三角洲行动（PC 端）口琴键位与音高的唯一权威定义。
///
/// 事实来源（多个互相独立的社区项目一致，且与游戏内 UI 文案一致）：
///   · 8 个音符键  Z X C V B N M ,  →  简谱 1 2 3 4 5 6 7 高音1
///   · 鼠标左键按住 = 降一个八度，鼠标右键按住 = 升一个八度，鼠标中键按住 = 升半音
///   · 三个修饰键都属于"按住生效"，可以组合（八度 + 半音）
///
/// 因此可发声域是 48..85（C3..C#6，全部半音），公式：
///   pitch = 60 + 键位半音 + 12 * 八度修饰 + (半音修饰 ? 1 : 0)
///
/// 注意：中音 1 的绝对音高（C4 还是 C5）各方标注不一（有项目按 C5 记），
/// 但相对音程结构完全一致。本程序取 C4 = MIDI 60，与 Dr-hydra / HarmonicaPlayer 一致。
/// 绝对八度编号只影响显示，不影响任何相对音程。
/// </summary>
public static class HarmonicaMap
{
    public const int RootMidi = 60;   // 中音 1 = C4
    public const int MinPitch = 48;   // C3
    public const int MaxPitch = 85;   // C#6

    public sealed record BaseKey(char Key, int Degree, int Semitone, int IntrinsicOctave, int Index);

    /// <summary>8 个音符键。Degree 为简谱级数（8 = 该音区的高音 do）。</summary>
    public static readonly BaseKey[] BaseKeys =
    [
        new('Z', 1, 0, 0, 0),
        new('X', 2, 2, 0, 1),
        new('C', 3, 4, 0, 2),
        new('V', 4, 5, 0, 3),
        new('B', 5, 7, 0, 4),
        new('N', 6, 9, 0, 5),
        new('M', 7, 11, 0, 6),
        new(',', 8, 12, 1, 7),
    ];

    public static BaseKey? FindKey(char c)
    {
        foreach (var k in BaseKeys)
        {
            if (k.Key == c) return k;
        }
        return null;
    }

    /// <summary>简谱级数（1..8）→ 相对中音 1 的半音数。</summary>
    private static readonly int[] DegreeSemitone = [0, 0, 2, 4, 5, 7, 9, 11, 12];

    public static int DegreeToSemitone(int degree) =>
        degree >= 1 && degree <= 8 ? DegreeSemitone[degree] : throw new ArgumentOutOfRangeException(nameof(degree));

    /// <summary>一种按法：键 + 八度修饰 + 是否按半音键。</summary>
    public sealed record Fingering(BaseKey Base, int OctaveModifier, bool Sharp)
    {
        public int Pitch => HarmonicaMap.RootMidi + Base.Semitone + OctaveModifier * 12 + (Sharp ? 1 : 0);
        public int DisplayOctave => Base.IntrinsicOctave + OctaveModifier;

        /// <summary>给人看的写法：↓# 之类。</summary>
        public string ModifierLabel =>
            (OctaveModifier > 0 ? "↑" : OctaveModifier < 0 ? "↓" : "") + (Sharp ? "#" : "");

        public override string ToString() => $"{KeyDisplay}{ModifierLabel}";

        public string KeyDisplay => Base.Key == ',' ? "," : Base.Key.ToString();
    }

    private static readonly int[] OctaveModifiers = [-1, 0, 1];

    /// <summary>枚举所有能发出该音高的按法（顺序固定：键顺序 → 八度 → 半音）。</summary>
    public static List<Fingering> FingeringsFor(int pitch)
    {
        var list = new List<Fingering>(2);
        foreach (var key in BaseKeys)
        {
            foreach (var oct in OctaveModifiers)
            {
                foreach (var sharp in new[] { false, true })
                {
                    if (RootMidi + key.Semitone + oct * 12 + (sharp ? 1 : 0) == pitch)
                    {
                        list.Add(new Fingering(key, oct, sharp));
                    }
                }
            }
        }
        return list;
    }

    public static bool IsPlayable(int pitch) => pitch >= MinPitch && pitch <= MaxPitch;

    /// <summary>超出音域时按八度折叠回可吹范围（返回 0 表示无法折叠）。</summary>
    public static int FoldOctave(int pitch)
    {
        var p = pitch;
        while (p < MinPitch) p += 12;
        while (p > MaxPitch) p -= 12;
        return p >= MinPitch && p <= MaxPitch ? p : 0;
    }

    private static readonly string[] NoteNames =
        ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    public static string NoteName(int pitch)
    {
        var pc = ((pitch % 12) + 12) % 12;
        var oct = (int)Math.Floor(pitch / 12.0) - 1;
        return NoteNames[pc] + oct;
    }

    public static double Frequency(int pitch) => 440.0 * Math.Pow(2.0, (pitch - 69) / 12.0);

    private static readonly string[] DegreeNames = ["1", "#1", "2", "#2", "3", "4", "#4", "5", "#5", "6", "#6", "7"];

    /// <summary>相对中音区的简谱写法，例如 1 / #4 / 3' / 5, 。</summary>
    public static string JianpuName(int pitch)
    {
        var semitone = pitch - RootMidi;
        var oct = (int)Math.Floor(semitone / 12.0);
        var pc = semitone - oct * 12;
        if (pc < 0) { pc += 12; oct -= 1; }

        var body = DegreeNames[pc];
        return oct switch
        {
            0 => body,
            > 0 => body + new string('\'', oct),
            _ => body + new string(',', -oct),
        };
    }
}
