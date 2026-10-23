using UnityEditor;
using UnityEditorInternal;

namespace DashClone.EditorTools
{
    /// <summary>
    /// Buộc Play mode chạy frame liên tục kể cả khi cửa sổ Unity không được focus,
    /// để Profiler ghi được dữ liệu trong các lần chạy tự động.
    /// </summary>
    public static class FrameDriver
    {
        static bool _on;

        public static void Start(bool profile)
        {
            if (!_on) EditorApplication.update += Pump;
            _on = true;
            if (profile)
            {
                ProfilerDriver.ClearAllFrames();
                ProfilerDriver.profileEditor = false;
                ProfilerDriver.enabled = true;
            }
        }

        public static void Stop()
        {
            if (_on) EditorApplication.update -= Pump;
            _on = false;
            ProfilerDriver.enabled = false;
        }

        public static int FirstFrame => ProfilerDriver.firstFrameIndex;
        public static int LastFrame => ProfilerDriver.lastFrameIndex;

        static void Pump()
        {
            if (EditorApplication.isPlaying && !EditorApplication.isPaused)
                EditorApplication.QueuePlayerLoopUpdate();
        }
    }
}
