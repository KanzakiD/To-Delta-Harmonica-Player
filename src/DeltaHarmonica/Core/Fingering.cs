using System.Globalization;

namespace DeltaHarmonica.Core;

public sealed record FingeredNote(Core.ScoreNote Note, HarmonicaMap.Fingering Fingering);

public sealed class FingeringResult
{
    public List<FingeredNote> Notes { get; } = [];
    public List<Core.ScoreNote> Unplayable { get; } = [];
    public int ModifierChanges { get; set; }
    public double Cost { get; set; }
}

/// <summary>
/// 指法分配：同一个音高往往有多种按法（例如 C5 既可以是逗号键，也可以是 Z+右键），
/// 选哪一种会影响"修饰键切换次数"——切换越多越容易在游戏里产生多余的中间音，
/// 也更容易手忙脚乱。这里用动态规划求全局最优（代价模型参考 Dr-hydra/Delta-Force-Harmonica
/// 的 harmonica optimizer：优先"少按修饰键、少换键位"）。
/// </summary>
public static class FingeringOptimizer
{
    private static double LocalCost(HarmonicaMap.Fingering f) =>
        (f.Sharp ? 0.45 : 0) + (f.OctaveModifier == 0 ? 0 : 0.22);

    private static double TransitionCost(HarmonicaMap.Fingering a, HarmonicaMap.Fingering b)
    {
        var cost = Math.Abs(a.Base.Index - b.Base.Index) * 0.16;
        if (a.Sharp != b.Sharp) cost += 1.9;
        if (a.OctaveModifier != b.OctaveModifier) cost += 2.5 * Math.Abs(a.OctaveModifier - b.OctaveModifier);
        return cost;
    }

    public static FingeringResult Assign(IReadOnlyList<Core.ScoreNote> notes, int transpose = 0)
    {
        var result = new FingeringResult();

        var layers = new List<List<HarmonicaMap.Fingering>>();
        var usable = new List<Core.ScoreNote>();

        foreach (var note in notes)
        {
            var pitch = note.Pitch + transpose;
            var cands = HarmonicaMap.FingeringsFor(pitch);
            if (cands.Count == 0)
            {
                result.Unplayable.Add(note);
                continue;
            }
            usable.Add(note);
            layers.Add(cands);
        }

        if (layers.Count == 0) return result;

        var costs = new double[layers.Count][];
        var back = new int[layers.Count][];

        for (var i = 0; i < layers.Count; i++)
        {
            costs[i] = new double[layers[i].Count];
            back[i] = new int[layers[i].Count];
            for (var c = 0; c < layers[i].Count; c++)
            {
                if (i == 0)
                {
                    costs[i][c] = LocalCost(layers[i][c]);
                    back[i][c] = -1;
                    continue;
                }

                var best = double.PositiveInfinity;
                var bestIdx = 0;
                for (var p = 0; p < layers[i - 1].Count; p++)
                {
                    var cost = costs[i - 1][p] + TransitionCost(layers[i - 1][p], layers[i][c]) + LocalCost(layers[i][c]);
                    if (cost < best) { best = cost; bestIdx = p; }
                }
                costs[i][c] = best;
                back[i][c] = bestIdx;
            }
        }

        var last = costs[^1];
        var chosen = 0;
        for (var c = 1; c < last.Length; c++)
        {
            if (last[c] < last[chosen]) chosen = c;
        }

        var picks = new HarmonicaMap.Fingering[layers.Count];
        var cursor = chosen;
        for (var i = layers.Count - 1; i >= 0; i--)
        {
            picks[i] = layers[i][cursor];
            cursor = back[i][cursor];
        }

        var changes = 0;
        for (var i = 0; i < picks.Length; i++)
        {
            result.Notes.Add(new FingeredNote(usable[i], picks[i]));
            if (i > 0 && (picks[i].Sharp != picks[i - 1].Sharp || picks[i].OctaveModifier != picks[i - 1].OctaveModifier))
            {
                changes++;
            }
        }

        result.Cost = last[chosen];
        result.ModifierChanges = changes;
        return result;
    }

    public static string Describe(FingeringResult result) =>
        $"{result.Notes.Count} 个音 · 修饰键切换 {result.ModifierChanges} 次" +
        (result.Unplayable.Count > 0 ? $" · {result.Unplayable.Count} 个音无法演奏" : "");
}
