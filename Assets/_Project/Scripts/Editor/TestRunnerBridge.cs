using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace DashClone.EditorTools
{
    /// <summary>
    /// Chạy Unity Test Runner và ghi tóm tắt ra Temp/dashclone_test_results.txt (dùng cho CI/công cụ tự động).
    /// Callback được đăng ký lại sau mỗi domain reload nên chạy được cả PlayMode.
    /// </summary>
    [InitializeOnLoad]
    public static class TestRunnerBridge
    {
        public static string ResultPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "dashclone_test_results.txt"));

        static TestRunnerBridge()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Callbacks());
        }

        [MenuItem("DashClone/Run Tests/EditMode", priority = 40)]
        public static void RunEditMode() => Run(TestMode.EditMode);

        [MenuItem("DashClone/Run Tests/PlayMode", priority = 41)]
        public static void RunPlayMode() => Run(TestMode.PlayMode);

        public static void Run(TestMode mode)
        {
            if (File.Exists(ResultPath)) File.Delete(ResultPath);
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.Execute(new ExecutionSettings(new Filter { testMode = mode, assemblyNames = new[] { "DashClone.Tests." + mode } }));
        }

        sealed class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"{result.Name}: {result.ResultState} — passed {result.PassCount}, failed {result.FailCount}, skipped {result.SkipCount}, {result.Duration:0.0}s");
                Collect(result, sb);
                Directory.CreateDirectory(Path.GetDirectoryName(ResultPath));
                File.WriteAllText(ResultPath, sb.ToString());
                Debug.Log("[Tests] " + sb.ToString().Split('\n')[0]);
            }

            static void Collect(ITestResultAdaptor r, StringBuilder sb)
            {
                if (!r.HasChildren)
                {
                    if (r.TestStatus == TestStatus.Failed)
                        sb.AppendLine($"FAILED {r.FullName}\n  {r.Message?.Trim()}\n  {FirstLines(r.StackTrace, 3)}");
                    return;
                }
                foreach (var c in r.Children) Collect(c, sb);
            }

            static string FirstLines(string s, int n)
            {
                if (string.IsNullOrEmpty(s)) return "";
                var lines = s.Split('\n');
                return string.Join("\n  ", lines, 0, System.Math.Min(n, lines.Length)).Trim();
            }
        }
    }
}
