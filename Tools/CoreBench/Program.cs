using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DashClone.Core;

// Đo chọn object trong vùng nhìn khi camera quét hết level: cửa sổ x cũ (LevelView trước ViewCuller) so với ViewCuller.
// Cả hai đều tính vòng object động (trigger Move, offset 0) như LevelView thật.
// Cách dùng: dotnet run -c Release -- <level.json> [viewWidth] [aspect]
static class Program
{
    const float OldMargin = 6f;   // Margin 4 + 2 của LevelView cũ

    static int Main(string[] args)
    {
        float viewW = args.Length > 1 ? float.Parse(args[1]) : 20f;
        float aspect = args.Length > 2 ? float.Parse(args[2]) : 16f / 9f;
        float viewH = viewW / aspect;

        var data = LevelSerializer.FromJson(File.ReadAllText(args[0]));
        var baked = LevelBaker.Bake(data, new PhysicsConfig());
        int n = baked.Count;
        var x = new float[n]; var y = new float[n]; var r = new float[n]; var ex = new bool[n];
        var staticPrefix = new int[n + 1];
        var dynList = new List<int>();
        for (int i = 0; i < n; i++)
        {
            ref readonly var o = ref baked.Objects[i];
            x[i] = o.X; y[i] = o.Y;
            float s = Math.Abs(baked.Source.Objects[o.SourceIndex].Scale);
            r[i] = Math.Max(0.8f, 0.71f * s) * 1.1f;   // xấp xỉ bán kính bao (LevelView dùng kích thước hình thật)
            ex[i] = baked.IsDynamic[i];
            if (ex[i]) dynList.Add(i);
            staticPrefix[i + 1] = staticPrefix[i] + (ex[i] ? 0 : 1);
        }
        var dyn = dynList.ToArray();
        var dynOn = new bool[n];
        Console.WriteLine($"Level: {data.Name}  objects={n} (động {dyn.Length})  view={viewW}x{viewH:F2}");

        float minX = x[0], maxX = x[n - 1];
        // Camera: x quét đều, y bám trung vị y các object quanh đó (xấp xỉ đường đi của người chơi).
        const float speed = 10.4f, dt = 1f / 60f;
        int frames = (int)((maxX - minX) / (speed * dt)) + 1;
        var camX = new float[frames]; var camY = new float[frames];
        float cy = 10f;
        for (int f = 0; f < frames; f++)
        {
            float cx = minX + f * speed * dt;
            camX[f] = cx;
            if (f % 30 == 0)
            {
                int a = Lower(x, cx - 10f), b = Lower(x, cx + 10f);
                if (b > a)
                {
                    var ys = new float[b - a];
                    Array.Copy(y, a, ys, 0, b - a);
                    Array.Sort(ys);
                    cy = cy * 0.7f + ys[ys.Length / 2] * 0.3f;
                }
            }
            camY[f] = cy;
        }
        Console.WriteLine($"Camera quét x [{minX:F0}, {maxX:F0}], {frames} frame @60fps");

        long sink = 0;
        var range = new ViewRange[frames];
        for (int f = 0; f < frames; f++)
            range[f] = new ViewRange(camX[f] - viewW * 0.5f, camY[f] - viewH * 0.5f, camX[f] + viewW * 0.5f, camY[f] + viewH * 0.5f);

        // ---- Cũ: [lo,hi) theo x, lề 6, mọi y; object động xét theo x ----
        double oldSel = double.MaxValue, oldAll = double.MaxValue;
        for (int pass = 0; pass < 5; pass++)
        {
            var sw = Stopwatch.StartNew();
            for (int f = 0; f < frames; f++)
            {
                OldFrame(x, y, r, ex, dyn, range[f], false, out int act);
                sink += act;
            }
            oldSel = Math.Min(oldSel, sw.Elapsed.TotalMilliseconds * 1e6 / frames);
            sw.Restart();
            for (int f = 0; f < frames; f++)
            {
                sink += OldFrame(x, y, r, ex, dyn, range[f], true, out _);
            }
            oldAll = Math.Min(oldAll, sw.Elapsed.TotalMilliseconds * 1e6 / frames);
        }
        int oldPeak = 0; long oldSum = 0, oldChurn = 0; int prevLo = 0, prevHi = 0;
        for (int f = 0; f < frames; f++)
        {
            int lo = Lower(x, range[f].MinX - OldMargin), hi = Lower(x, range[f].MaxX + OldMargin);
            int act = staticPrefix[hi] - staticPrefix[lo];
            for (int d = 0; d < dyn.Length; d++) { float xx = x[dyn[d]]; if (xx >= range[f].MinX - OldMargin && xx <= range[f].MaxX + OldMargin) act++; }
            oldPeak = Math.Max(oldPeak, act); oldSum += act;
            if (f > 0) oldChurn += Math.Abs(staticPrefix[lo] - staticPrefix[prevLo]) + Math.Abs(staticPrefix[hi] - staticPrefix[prevHi]);
            prevLo = lo; prevHi = hi;
        }

        // ---- Mới: ViewCuller + vòng động theo hình chữ nhật ----
        double newSel = double.MaxValue, newAll = double.MaxValue;
        for (int pass = 0; pass < 5; pass++)
        {
            var c = new ViewCuller(x, y, r, ex); Array.Clear(dynOn, 0, n);
            var sw = Stopwatch.StartNew();
            for (int f = 0; f < frames; f++)
            {
                c.Update(range[f]);
                DynStep(range[f], dyn, dynOn, x, y, r, out int dv, out _);
                sink += c.VisibleCount + dv;
            }
            newSel = Math.Min(newSel, sw.Elapsed.TotalMilliseconds * 1e6 / frames);

            c = new ViewCuller(x, y, r, ex); Array.Clear(dynOn, 0, n);
            sw.Restart();
            for (int f = 0; f < frames; f++)
            {
                c.Update(range[f]);
                DynStep(range[f], dyn, dynOn, x, y, r, out int dv, out _);
                var vis = c.Visible; int cnt = c.VisibleCount;
                float acc = dv;
                for (int k = 0; k < cnt; k++) { int i = vis[k]; acc += x[i] * 0.5f + y[i] * 0.25f + r[i]; }
                for (int d = 0; d < dyn.Length; d++) { int i = dyn[d]; if (dynOn[i]) acc += x[i] * 0.5f + y[i] * 0.25f + r[i]; }
                sink += (long)acc;
            }
            newAll = Math.Min(newAll, sw.Elapsed.TotalMilliseconds * 1e6 / frames);
        }
        int newPeak = 0, estimate; long newSum = 0, newChurn = 0;
        double estMs;
        {
            var c = new ViewCuller(x, y, r, ex); Array.Clear(dynOn, 0, n);
            var swb = Stopwatch.StartNew();
            estimate = c.EstimatePeak(viewW, viewH) + dyn.Length;
            estMs = swb.Elapsed.TotalMilliseconds;
            for (int f = 0; f < frames; f++)
            {
                c.Update(range[f]);
                DynStep(range[f], dyn, dynOn, x, y, r, out int dv, out int dch);
                newPeak = Math.Max(newPeak, c.VisibleCount + dv); newSum += c.VisibleCount + dv;
                newChurn += c.Entered.Count + c.Exited.Count + dch;
            }
        }

        Console.WriteLine($"EstimatePeak (một lần lúc Bind): {estMs:F1} ms");
        Console.WriteLine();
        Console.WriteLine("                         CŨ (cửa sổ x)     MỚI (ViewCuller)");
        Console.WriteLine($"object hiện, trung bình  {oldSum / (double)frames,14:F0}   {newSum / (double)frames,14:F0}");
        Console.WriteLine($"object hiện, đỉnh        {oldPeak,14}   {newPeak,14}");
        Console.WriteLine($"gắn/bỏ renderer /frame   {oldChurn / (double)frames,14:F2}   {newChurn / (double)frames,14:F2}");
        Console.WriteLine($"chọn object, ns/frame    {oldSel,14:F0}   {newSel,14:F0}   (gồm vòng {dyn.Length} object động)");
        Console.WriteLine($"chọn + duyệt, ns/frame   {oldAll,14:F0}   {newAll,14:F0}   (duyệt = đọc 3 mảng, giả lập AnimateOne)");
        Console.WriteLine($"pool tạo sẵn (renderer)  {oldPeak + dyn.Length,14}   {estimate,14}   (đỉnh/ước lượng tĩnh + chừa chỗ cho cả {dyn.Length} object động)");
        Console.WriteLine($"  riêng phần tĩnh        {oldPeak,14}   {estimate - dyn.Length,14}");
        Console.WriteLine($"(sink {sink})");
        return 0;
    }

    static long OldFrame(float[] x, float[] y, float[] r, bool[] ex, int[] dyn, in ViewRange v, bool touch, out int active)
    {
        int lo = Lower(x, v.MinX - OldMargin), hi = Lower(x, v.MaxX + OldMargin);
        float acc = 0f; int act = 0;
        if (touch)
        {
            for (int i = lo; i < hi; i++) if (!ex[i]) { acc += x[i] * 0.5f + y[i] * 0.25f + r[i]; act++; }
        }
        float dl = v.MinX - OldMargin, dr = v.MaxX + OldMargin;
        for (int d = 0; d < dyn.Length; d++)
        {
            int i = dyn[d]; float xx = x[i];
            if (xx >= dl && xx <= dr) { act++; if (touch) acc += xx * 0.5f + y[i] * 0.25f + r[i]; }
        }
        active = act + (hi - lo);
        return (long)acc + act;
    }

    // Bản sao vòng object động của LevelView.UpdateWindow (offset 0): vào theo lề vào, giữ theo lề ra.
    static void DynStep(in ViewRange v, int[] dyn, bool[] on, float[] x, float[] y, float[] r, out int visible, out int changes)
    {
        var enter = v.Expanded(ViewCuller.DefaultEnterMargin);
        var keep = v.Expanded(Math.Max(ViewCuller.DefaultEnterMargin, ViewCuller.DefaultExitMargin));
        int vis = 0, ch = 0;
        for (int d = 0; d < dyn.Length; d++)
        {
            int i = dyn[d];
            bool now = (on[i] ? keep : enter).Overlaps(x[i], y[i], r[i]);
            if (now != on[i]) { on[i] = now; ch++; }
            if (now) vis++;
        }
        visible = vis; changes = ch;
    }

    static int Lower(float[] a, float v)
    {
        int lo = 0, hi = a.Length;
        while (lo < hi) { int m = (lo + hi) >> 1; if (a[m] < v) lo = m + 1; else hi = m; }
        return lo;
    }
}
