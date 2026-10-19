#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor.Profiling;
using UnityEditorInternal;

namespace DashClone.Tests
{
    /// <summary>
    /// Đọc dữ liệu Profiler đã ghi và gom các mẫu GC.Alloc theo chuỗi gọi. Chỉ tính những mẫu nằm dưới
    /// code của DashClone (marker "DashClone.*" hoặc hàm trong DashClone.*.dll), để tách khỏi phần cấp phát
    /// của Editor và package khác.
    /// </summary>
    public static class AllocationProfiler
    {
        public struct Report
        {
            public int Frames;
            public long DashCloneBytes;
            public long OtherBytes;
            public List<KeyValuePair<string, long>> TopDashClone;
            public List<KeyValuePair<string, long>> TopOther;
        }

        public static Report Analyse(int firstFrame, int lastFrame)
        {
            var mine = new Dictionary<string, long>();
            var other = new Dictionary<string, long>();
            var report = new Report();
            for (int f = firstFrame; f <= lastFrame; f++)
            {
                using (var view = ProfilerDriver.GetRawFrameDataView(f, 0))
                {
                    if (view == null || !view.valid) continue;
                    report.Frames++;
                    int gc = view.GetMarkerId("GC.Alloc");
                    var parents = new int[view.sampleCount];
                    var open = new Stack<(int idx, int end)>();
                    for (int i = 0; i < view.sampleCount; i++)
                    {
                        while (open.Count > 0 && open.Peek().end <= i) open.Pop();
                        parents[i] = open.Count > 0 ? open.Peek().idx : -1;
                        int children = view.GetSampleChildrenCountRecursive(i);
                        if (children > 0) open.Push((i, i + children + 1));
                        if (view.GetSampleMarkerId(i) != gc) continue;

                        long bytes = view.GetSampleMetadataAsLong(i, 0);
                        bool ours = false;
                        string path = "";
                        for (int p = parents[i], depth = 0; p >= 0; p = parents[p], depth++)
                        {
                            string name = view.GetSampleName(p);
                            if (name.StartsWith("DashClone")) ours = true;
                            if (depth < 4) path = name + (path.Length == 0 ? "" : " > " + path);
                        }
                        var bucket = ours ? mine : other;
                        bucket[path] = (bucket.TryGetValue(path, out var t) ? t : 0) + bytes;
                        if (ours) report.DashCloneBytes += bytes;
                        else report.OtherBytes += bytes;
                    }
                }
            }
            report.TopDashClone = mine.OrderByDescending(k => k.Value).Take(10).ToList();
            report.TopOther = other.OrderByDescending(k => k.Value).Take(5).ToList();
            return report;
        }

        public static string Format(Report r)
        {
            var lines = new List<string> { $"{r.Frames} frame — DashClone: {r.DashCloneBytes} B, khác (Editor/package): {r.OtherBytes} B" };
            foreach (var kv in r.TopDashClone) lines.Add($"  [DashClone] {kv.Value} B  {kv.Key}");
            foreach (var kv in r.TopOther) lines.Add($"  [khác] {kv.Value} B  {kv.Key}");
            return string.Join("\n", lines);
        }
    }
}
#endif
