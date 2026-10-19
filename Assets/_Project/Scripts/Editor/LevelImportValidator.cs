using System.IO;
using DashClone.Core;
using DashClone.Game;
using UnityEditor;
using UnityEngine;

namespace DashClone.EditorTools
{
    /// <summary>Kiểm tra hợp lệ mỗi khi file level JSON được import (TECH_PLAN 6).</summary>
    sealed class LevelImportValidator : AssetPostprocessor
    {
        const string LevelsDir = "Assets/_Project/Data/Levels";

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            bool catalogDirty = false;
            foreach (var path in imported)
            {
                if (!IsLevel(path)) continue;
                catalogDirty = true;
                Validate(path, true);
            }
            foreach (var path in deleted)
                if (IsLevel(path)) catalogDirty = true;

            if (catalogDirty)
            {
                var catalog = AssetDatabase.LoadAssetAtPath<LevelCatalog>("Assets/_Project/Data/LevelCatalog.asset");
                if (catalog != null)
                    EditorApplication.delayCall += () => { ProjectSetup.RefreshCatalog(catalog); AssetDatabase.SaveAssets(); };
            }
        }

        static bool IsLevel(string path)
            => path.EndsWith(".json") && Path.GetDirectoryName(path).Replace('\\', '/') == LevelsDir;

        public static bool Validate(string path, bool log)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            try
            {
                var level = LevelSerializer.FromJson(File.ReadAllText(path));
                var issues = LevelValidator.Validate(level);
                if (log)
                    foreach (var i in issues)
                        Debug.LogWarning($"[Level] {Path.GetFileName(path)}: {i}", asset);
                return issues.Count == 0;
            }
            catch (System.FormatException e)
            {
                if (log) Debug.LogError($"[Level] {Path.GetFileName(path)}: {e.Message}", asset);
                return false;
            }
        }

        [MenuItem("DashClone/Validate All Levels", priority = 21)]
        static void ValidateAll()
        {
            int ok = 0, bad = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:TextAsset", new[] { LevelsDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!IsLevel(path)) continue;
                if (Validate(path, true)) ok++;
                else bad++;
            }
            Debug.Log($"[Level] Kiểm tra xong: {ok} hợp lệ, {bad} có vấn đề.");
        }

        [MenuItem("DashClone/Solve Levels (regenerate replays)", priority = 22)]
        static void SolveAll()
        {
            var cfgAsset = AssetDatabase.LoadAssetAtPath<PhysicsConfigAsset>("Assets/_Project/Data/Physics/PhysicsConfig.asset");
            var cfg = cfgAsset != null ? cfgAsset.CreateRuntimeCopy() : new PhysicsConfig();
            Directory.CreateDirectory(LevelsDir + "/Replays");
            foreach (var guid in AssetDatabase.FindAssets("t:TextAsset", new[] { LevelsDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!IsLevel(path)) continue;
                var level = LevelSerializer.FromJson(File.ReadAllText(path));
                var sim = new GameSimulation(LevelBaker.Bake(level, cfg), cfg);
                var replay = new LevelSolver().Solve(sim);
                string name = Path.GetFileNameWithoutExtension(path);
                if (replay == null)
                {
                    Debug.LogWarning($"[Level] {name}: bộ giải không tìm được đường thắng.");
                    continue;
                }
                replay.Level = name;
                File.WriteAllText($"{LevelsDir}/Replays/{name}.replay.json", replay.ToJson());
                Debug.Log($"[Level] {name}: tìm được đường thắng ({replay.Length / (float)PhysicsConfig.TickRate:0.0} s).");
            }
            AssetDatabase.Refresh();
        }
    }
}
