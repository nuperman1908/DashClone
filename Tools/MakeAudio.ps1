# Soạn và xuất file âm thanh (WAV 16-bit mono 44.1kHz) vào Assets/_Project/Resources.
#   Sfx/    : hiệu ứng ngắn (jump, death, win, click, checkpoint)
#   Loops/  : vòng nhạc nền dự phòng cho level không có bài riêng, theo nhiều BPM (loop_<bpm>.wav)
# Chạy:  powershell -ExecutionPolicy Bypass -File Tools\MakeAudio.ps1
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..\Assets\_Project\Resources'
New-Item -ItemType Directory -Force (Join-Path $root 'Sfx'), (Join-Path $root 'Loops') | Out-Null
$root = (Resolve-Path $root).Path

Add-Type -TypeDefinition @"
using System;
using System.IO;

public static class Composer
{
    const int Rate = 44100;
    static uint noiseState = 22222;

    static double Noise()
    {
        noiseState ^= noiseState << 13; noiseState ^= noiseState >> 17; noiseState ^= noiseState << 5;
        return (noiseState / (double)uint.MaxValue) * 2.0 - 1.0;
    }
    static double Sine(double t, double f) { return Math.Sin(2.0 * Math.PI * f * t); }
    static double Square(double t, double f) { double p = t * f - Math.Floor(t * f); return p < 0.5 ? 1.0 : -1.0; }
    static double Saw(double t, double f) { double p = t * f - Math.Floor(t * f); return p * 2.0 - 1.0; }
    static double Tri(double t, double f) { double p = t * f - Math.Floor(t * f); return 4.0 * Math.Abs(p - 0.5) - 1.0; }
    static double Lerp(double a, double b, double k) { return a + (b - a) * k; }
    static double Env(double t, double d, double a) { return t < a ? t / a : Math.Max(0.0, 1.0 - (t - a) / Math.Max(0.0001, d - a)); }
    static double Hz(double baseHz, double semis) { return baseHz * Math.Pow(2.0, semis / 12.0); }

    static void WriteWav(string path, double[] data)
    {
        using (var fs = new FileStream(path, FileMode.Create))
        using (var w = new BinaryWriter(fs))
        {
            int bytes = data.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes);
            w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
            for (int i = 0; i < data.Length; i++)
            {
                double s = Math.Max(-1.0, Math.Min(1.0, data[i]));
                w.Write((short)Math.Round(s * 32767.0));
            }
        }
    }

    delegate double Voice(double t, double d);

    static void Sfx(string dir, string name, double dur, Voice v)
    {
        int n = (int)Math.Ceiling(dur * Rate);
        var data = new double[n];
        for (int i = 0; i < n; i++) data[i] = v(i / (double)Rate, dur);
        WriteWav(Path.Combine(dir, name + ".wav"), data);
    }

    public static void MakeSfx(string dir)
    {
        noiseState = 22222;
        Sfx(dir, "jump", 0.06, (t, d) => Square(t, Lerp(520, 780, t / d)) * Env(t, d, 0.002) * 0.25);
        Sfx(dir, "death", 0.45, (t, d) =>
            (Noise() * Lerp(0.6, 0, t / d) + Sine(t, 90.0 * (1.0 - t / d)) * 0.4) * Env(t, d, 0.001));
        Sfx(dir, "win", 1.2, (t, d) =>
        {
            double[] notes = { 523.25, 659.25, 783.99, 1046.5 };
            int i = Math.Min(3, (int)(t / 0.12));
            return Square(t, notes[i]) * 0.18 * Env(t, d, 0.005);
        });
        Sfx(dir, "click", 0.03, (t, d) => Sine(t, 1500) * Env(t, d, 0.001) * 0.3);
        Sfx(dir, "checkpoint", 0.2, (t, d) => Sine(t, t < 0.08 ? 660 : 990) * Env(t, d, 0.002) * 0.3);
    }

    // Vòng nhạc 8 ô nhịp, Am - F - C - G (mỗi hợp âm 2 ô nhịp). Giai điệu viết tay theo nửa cung so với gốc hợp âm,
    // 32 nốt 1/16 cho mỗi hợp âm, -99 = nghỉ.
    static readonly int[] Roots = { 0, -4, 3, -2 };
    static readonly int[][] Lead =
    {
        new[] { 12, -99, 15, -99, 19, -99, 15, 12,  10, -99, 12, -99, 15, -99, 12, -99,
                12, -99, 15, -99, 19, -99, 22, 19,  17, -99, 15, -99, 12, -99, -99, -99 },
        new[] { 12, -99, 16, -99, 19, -99, 16, 12,  9, -99, 12, -99, 16, -99, 12, -99,
                12, -99, 16, -99, 19, -99, 21, 19,  16, -99, 12, -99, 9, -99, -99, -99 },
        new[] { 12, -99, 16, -99, 19, -99, 16, 12,  11, -99, 12, -99, 16, -99, 19, -99,
                24, -99, 19, -99, 16, -99, 19, 16,  12, -99, 11, -99, 12, -99, -99, -99 },
        new[] { 11, -99, 14, -99, 19, -99, 14, 11,  9, -99, 11, -99, 14, -99, 11, -99,
                14, -99, 19, -99, 23, -99, 19, 14,  11, -99, 14, -99, 19, -99, 19, -99 },
    };

    public static void MakeLoop(string path, double bpm)
    {
        noiseState = 22222;
        double beat = 60.0 / bpm;
        double length = 8 * 4 * beat;
        int n = (int)Math.Round(length * Rate);
        var data = new double[n];
        double baseHz = 110.0;
        double eighth = beat * 0.5, six = beat * 0.25;
        int[] arp = { 0, 7, 12, 15, 12, 7, 3, 7 };

        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double beatPos = t / beat;
            int beatIndex = (int)beatPos;
            double inBeat = (beatPos - beatIndex) * beat;
            int bar = beatIndex / 4;
            int chord = (bar / 2) % Roots.Length;
            int root = Roots[chord];
            double s = 0;

            // Kick mỗi phách
            s += Math.Sin(2 * Math.PI * (50 + 120 * Math.Exp(-inBeat * 30)) * inBeat) * Math.Exp(-inBeat * 9) * 0.55;
            // Snare phách 2 và 4
            if (beatIndex % 2 == 1) s += Noise() * Math.Exp(-inBeat * 22) * 0.25;
            // Hi-hat nửa phách
            double inHalf = t % eighth;
            if ((t % beat) >= eighth) s += Noise() * Math.Exp(-inHalf * 60) * 0.1;

            // Bass 1/8 (nốt gốc, ô lẻ nhảy lên quãng tám)
            double inEighth = t % eighth;
            int eighthIdx = (int)(t / eighth);
            double bassF = Hz(baseHz * 0.5, root + (eighthIdx % 4 == 3 ? 12 : 0));
            s += Saw(t, bassF) * 0.18 * Math.Exp(-inEighth * 6);

            // Pad hợp âm nền (tam giác, ba nốt gốc-3-5)
            double padLevel = 0.035;
            s += (Tri(t, Hz(baseHz * 2, root)) + Tri(t, Hz(baseHz * 2, root + 3)) + Tri(t, Hz(baseHz * 2, root + 7))) * padLevel;

            // Arpeggio 1/16 (nhỏ, làm nền)
            int step = (int)(t / six) % arp.Length;
            double inSix = t % six;
            s += Square(t, Hz(baseHz * 4, root + arp[step])) * 0.035 * Math.Exp(-inSix * 14);

            // Lead: chỉ vào từ ô nhịp 3 trở đi để có phần dạo đầu
            if (bar >= 2)
            {
                int ls = (int)(t / six);
                int[] line = Lead[chord];
                int posInChord = (ls % 32);
                int note = line[posInChord];
                if (note != -99)
                {
                    double inNote = t - ls * six;
                    s += (Square(t, Hz(baseHz * 4, root + note)) * 0.5 + Sine(t, Hz(baseHz * 4, root + note)) * 0.5)
                         * 0.09 * Math.Exp(-inNote * 7);
                }
            }
            data[i] = s * 0.8;
        }
        WriteWav(path, data);
    }
}
"@

Write-Host "Xuất âm thanh vào $root"
[Composer]::MakeSfx((Join-Path $root 'Sfx'))
foreach ($bpm in 100, 120, 132, 148, 170) {
    [Composer]::MakeLoop((Join-Path $root "Loops\loop_$bpm.wav"), $bpm)
}
Get-ChildItem (Join-Path $root 'Sfx'), (Join-Path $root 'Loops') -Filter *.wav | ForEach-Object { "  {0}  {1:N0} KB" -f $_.Name, ($_.Length / 1KB) }
Write-Host 'Xong.'
