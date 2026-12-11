using DeltaHarmonica.Core;

namespace DeltaHarmonica.Audio;

/// <summary>
/// 一个"口琴音"，完全由加法合成生成（不加载任何音频文件）。
///
/// 建模思路（自由簧口琴的声学特征）：
///   · 谐波列：自由簧的频谱是"奇次略强、随谐波次数缓慢衰减"，不是锯齿波那种 1/n；
///   · 共振峰：琴身与口腔形成 1.7kHz / 3.4kHz 两个宽共振峰 → 决定"簧片味"；
///   · 起音：簧片起振时频率略低（scoop），伴随一小段气流噪声（chiff）；
///   · 长音：约 150ms 后逐渐加入 5Hz 左右的自然颤音；
///   · 收音：松键后留 55–180ms 的指数衰减收尾，模拟簧片余振，同时避免爆音。
/// </summary>
public sealed class HarmonicaVoice
{
    private const int MaxHarmonics = 40;

    private readonly double _sampleRate;
    private readonly double _baseFreq;
    private readonly double _holdSec;
    private readonly double _totalSec;
    private readonly double _attackSec;
    private readonly double _releaseSec;
    private readonly double _gain;

    private readonly int _harmonics;
    private readonly double[] _amps = new double[MaxHarmonics];
    private readonly double[] _phase = new double[MaxHarmonics];
    private readonly double[] _phaseInc = new double[MaxHarmonics];

    private readonly double _vibratoDepth;
    private readonly double _brightness;
    private readonly double _breathAmt;

    private double _noiseLp1;
    private double _noiseLp2;
    private uint _rng;

    public double StartSec { get; }
    public bool Finished { get; private set; }

    public HarmonicaVoice(double startSec, double holdSec, int pitch, SynthSettings settings, double sampleRate, int seed)
    {
        StartSec = startSec;
        _sampleRate = sampleRate;
        _baseFreq = HarmonicaMap.Frequency(pitch);
        _holdSec = Math.Max(0.04, holdSec);
        // 收音：簧片离开气流后仍有余振。原来固定 35ms 指数硬切，稀疏曲目听起来像"打点"。
        // 这里按音长给 35–110ms，但最多占时值的 30%，保证每个音仍有足够的持续段。
        // 衰减段必须留在按住时长之内：试听与游戏共用时间轴，超出部分游戏里不会响。
        _releaseSec = Math.Clamp(_holdSec * 0.30, 0.035, 0.11);
        _attackSec = Math.Min(0.022, _holdSec * 0.4);
        _totalSec = _holdSec + _releaseSec;

        _brightness = Math.Clamp(settings.Brightness, 0, 1);
        _breathAmt = Math.Clamp(settings.Breath, 0, 1);
        _vibratoDepth = 0.0075 * Math.Clamp(settings.Vibrato, 0, 1);
        // 这里只做"单音归一"，音量统一由 PreviewPlayer 的输出级乘上，
        // 这样拖动音量滑块时正在响的音会立刻跟着变，而不是等下个音才生效。
        _gain = 0.5;

        _rng = (uint)(0x9E3779B9u ^ (uint)seed * 2654435761u);
        if (_rng == 0) _rng = 12345;

        // ---- 谐波表 ----
        var nyquist = sampleRate * 0.45;
        var count = 0;
        var sum = 0.0;
        for (var n = 1; n <= MaxHarmonics; n++)
        {
            var f = _baseFreq * n;
            if (f > nyquist) break;

            var amp = 1.0 / Math.Pow(n, 0.92);
            if ((n & 1) == 0) amp *= 0.62 + 0.1 * _brightness;

            amp *= Formant(f, _brightness);
            _amps[count] = amp;
            _phase[count] = NextDouble() * Math.PI * 2;
            _phaseInc[count] = 2.0 * Math.PI * f / sampleRate;
            sum += amp;
            count++;
        }

        if (count == 0)
        {
            _amps[0] = 1;
            _phaseInc[0] = 2.0 * Math.PI * _baseFreq / sampleRate;
            count = 1;
            sum = 1;
        }

        // 按能量（而非幅度和）归一，低音（谐波多）和高音（谐波少）听感才平顺
        sum = 0;
        for (var i = 0; i < count; i++) sum += _amps[i] * _amps[i];
        sum = Math.Sqrt(Math.Max(1e-9, sum));
        for (var i = 0; i < count; i++) _amps[i] /= sum;
        _harmonics = count;
    }

    /// <summary>两个宽共振峰，模拟琴身/口腔的染色。</summary>
    private static double Formant(double f, double brightness)
    {
        var f1 = 1700.0 + 300.0 * brightness;
        var g1 = 0.30 + 0.55 * brightness;
        var f2 = 3400.0 + 500.0 * brightness;
        var g2 = 0.10 + 0.30 * brightness;

        var d1 = (f - f1) / 950.0;
        var d2 = (f - f2) / 1500.0;
        return 1.0 + g1 * Math.Exp(-d1 * d1) + g2 * Math.Exp(-d2 * d2);
    }

    /// <summary>渲染一段到目标缓冲。t0 为 buffer[offset] 对应的曲内时间（秒）。</summary>
    public void Render(float[] buffer, int offset, int count, double t0)
    {
        var dt = 1.0 / _sampleRate;
        var twoPi = Math.PI * 2;

        for (var i = 0; i < count; i++)
        {
            var local = t0 + i * dt - StartSec;
            if (local < 0) continue;
            if (local >= _totalSec) { Finished = true; break; }

            // ---- 包络 ----
            double env;
            if (local < _attackSec)
            {
                var x = local / _attackSec;
                env = x * x * (3 - 2 * x);
            }
            else
            {
                var sustainSpan = Math.Max(1e-4, _holdSec - _attackSec - _releaseSec);
                var sus = 1.0 - 0.06 * Math.Min(1.0, (local - _attackSec) / sustainSpan);
                var relStart = _holdSec - _releaseSec;
                if (local < relStart)
                {
                    env = sus;
                }
                else
                {
                    var r = (local - relStart) / Math.Max(1e-4, _releaseSec);
                    env = sus * Math.Pow(Math.Max(0, 1 - r), 1.4);
                }
            }

            // ---- 频率（起音略低 + 自然颤音）----
            var vib = 1.0;
            if (_vibratoDepth > 0)
            {
                var ramp = Math.Clamp((local - 0.14) / 0.45, 0, 1);
                ramp = ramp * ramp * (3 - 2 * ramp);
                vib += _vibratoDepth * Math.Sin(twoPi * 5.1 * local) * ramp;
            }
            var scoop = 1.0 - 0.0045 * Math.Exp(-local / 0.035);
            var mul = vib * scoop;

            var sum = 0.0;
            for (var h = 0; h < _harmonics; h++)
            {
                _phase[h] += _phaseInc[h] * mul;
                if (_phase[h] > twoPi) _phase[h] -= twoPi;
                sum += _amps[h] * Math.Sin(_phase[h]);
            }

            // ---- 气声 ----
            var noise = 0.0;
            if (_breathAmt > 0.001)
            {
                var w = NextDouble() * 2 - 1;
                _noiseLp1 += (w - _noiseLp1) * 0.35;
                _noiseLp2 += (_noiseLp1 - _noiseLp2) * 0.09;
                var band = _noiseLp1 - _noiseLp2;
                var level = 0.13 * Math.Exp(-local / 0.030) + 0.016;
                noise = band * level * _breathAmt;
            }

            buffer[offset + i] += (float)((sum + noise) * env * _gain);
        }
    }

    private double NextDouble()
    {
        _rng ^= _rng << 13;
        _rng ^= _rng >> 17;
        _rng ^= _rng << 5;
        return (_rng & 0xFFFFFF) / (double)0x1000000;
    }
}
