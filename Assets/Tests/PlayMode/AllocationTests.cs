using System.Collections;
using DashClone.Core;
using DashClone.Game;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEditorInternal;
#endif
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DashClone.Tests
{
    /// <summary>
    /// GDD 12: 0 byte GC alloc trong vòng lặp chơi. Ghi Profiler trên frame thật rồi chỉ tính các mẫu
    /// GC.Alloc nằm dưới code DashClone (Editor và package khác cũng cấp phát nhưng không thuộc game).
    /// </summary>
    public class AllocationTests
    {
        const int WarmupFrames = 240;
        const int MeasuredFrames = 600;

        [UnityTest]
        public IEnumerator Gameplay_Frames_Do_Not_Allocate([Values(0, 1, 2)] int level)
        {
#if !UNITY_EDITOR
            Assert.Ignore("Cần Profiler của Editor");
            yield break;
#else
            SceneManager.LoadScene("Main");
            yield return null;
            yield return null;
            var app = GameApp.Instance;
            app.ManualStepping = true;
            app.StartLevel(level, false, Replay.FromJson(app.Catalog.ReplayFor(level).text));

            for (int i = 0; i < WarmupFrames; i++) { app.AdvanceFrame(1f / 60f); yield return null; }

            ProfilerDriver.ClearAllFrames();
            ProfilerDriver.profileEditor = false;
            ProfilerDriver.enabled = true;
            yield return null;
            int first = ProfilerDriver.lastFrameIndex + 1;
            for (int i = 0; i < MeasuredFrames && app.Simulation.Status == SimStatus.Running; i++)
            {
                app.AdvanceFrame(1f / 60f);
                yield return null;
            }
            int last = ProfilerDriver.lastFrameIndex;
            ProfilerDriver.enabled = false;

            var report = AllocationProfiler.Analyse(first, last);
            Debug.Log("[Alloc] level " + level + ": " + AllocationProfiler.Format(report));
            Assume.That(report.Frames, Is.GreaterThan(MeasuredFrames / 2), "Profiler không ghi đủ frame");
            Assert.That(report.DashCloneBytes, Is.EqualTo(0), AllocationProfiler.Format(report));
#endif
        }
    }
}
