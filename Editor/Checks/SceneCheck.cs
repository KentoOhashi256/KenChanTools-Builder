using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Profile;

namespace KenChanTools.Builder
{
    public sealed class SceneEntry
    {
        public string Path;
        public bool Enabled;
    }

    public sealed class SceneCheckResult
    {
        /// <summary>ビルドに入るシーン（有効で、ファイルがある物）。</summary>
        public List<string> Scenes = new List<string>();
        /// <summary>一覧に載っていて有効なのに、ファイルが無いシーン。</summary>
        public List<string> Missing = new List<string>();

        public bool Ok => Missing.Count == 0 && Scenes.Count > 0;

        /// <summary>止める理由の1行。問題が無ければ null。</summary>
        public string Problem
        {
            get
            {
                if (Missing.Count > 0) return "シーンのファイルが見つからない: " + string.Join("、", Missing.Select(System.IO.Path.GetFileName));
                if (Scenes.Count == 0) return "シーン一覧に有効なシーンが無い";
                return null;
            }
        }
    }

    /// <summary>
    /// シーンの抜けを、ビルドの前に見つける。Unity は無いシーンを黙ってビルドから外すので、
    /// 保存されたファイルの行と Unity が返す一覧を合わせ、有効な行のファイルがあるかを確かめる。
    /// </summary>
    public static class SceneCheck
    {
        public static SceneCheckResult Check(IEnumerable<SceneEntry> entries, Func<string, bool> fileExists)
        {
            var result = new SceneCheckResult();
            var seen = new HashSet<string>();
            foreach (var e in entries)
            {
                if (e == null || string.IsNullOrWhiteSpace(e.Path) || !e.Enabled) continue;
                var path = e.Path.Trim();
                if (!seen.Add(path)) continue;
                if (fileExists(path)) result.Scenes.Add(path);
                else result.Missing.Add(path);
            }
            return result;
        }

        /// <summary>
        /// EditorBuildSettings.asset や Build Profile の .asset の文字から、m_Scenes の行を読む。
        /// 「enabled: 1 / path: …」と「m_enabled / m_path」のどちらの書き方も読む。
        /// </summary>
        public static List<SceneEntry> ParseYaml(string yaml)
        {
            var list = new List<SceneEntry>();
            if (string.IsNullOrEmpty(yaml)) return list;
            var lines = yaml.Replace("\r", "").Split('\n');
            var inScenes = false;
            var indent = -1;
            SceneEntry cur = null;
            foreach (var raw in lines)
            {
                var trimmed = raw.TrimStart();
                var lineIndent = raw.Length - trimmed.Length;
                if (!inScenes)
                {
                    if (Regex.IsMatch(trimmed, "^m_Scenes:\\s*$")) { inScenes = true; indent = lineIndent; }
                    continue;
                }
                if (trimmed.Length == 0) continue;
                // m_Scenes と同じ深さか、それより浅い行で一覧が終わる（"- " で始まる行は一覧の中）
                if (lineIndent <= indent && !trimmed.StartsWith("- ")) break;
                var item = trimmed.StartsWith("- ");
                var body = item ? trimmed.Substring(2).TrimStart() : trimmed;
                if (item) { cur = new SceneEntry { Enabled = true }; list.Add(cur); }
                if (cur == null) continue;
                var m = Regex.Match(body, "^(?:m_)?enabled:\\s*(\\d)", RegexOptions.IgnoreCase);
                if (m.Success) { cur.Enabled = m.Groups[1].Value != "0"; continue; }
                m = Regex.Match(body, "^(?:m_)?path:\\s*(.*)$", RegexOptions.IgnoreCase);
                if (m.Success) cur.Path = Unquote(m.Groups[1].Value.Trim());
            }
            return list;
        }

        static string Unquote(string s)
        {
            if (s.Length >= 2 && (s[0] == '"' || s[0] == '\'') && s[s.Length - 1] == s[0]) return s.Substring(1, s.Length - 2);
            return s;
        }

        /// <summary>このデバイスのビルドで使うシーンを確かめる。</summary>
        public static SceneCheckResult ForDevice(Device device, string projectPath)
        {
            var entries = new List<SceneEntry>();
            BuildProfile profile = device.IsProfile ? AssetDatabase.LoadAssetAtPath<BuildProfile>(device.ProfilePath) : null;
            if (profile != null && profile.overrideGlobalScenes)
            {
                entries.AddRange(ParseYaml(ReadText(Path.Combine(projectPath, device.ProfilePath))));
                entries.AddRange(profile.scenes.Select(s => new SceneEntry { Path = s.path, Enabled = s.enabled }));
            }
            else
            {
                entries.AddRange(ParseYaml(ReadText(Path.Combine(projectPath, "ProjectSettings", "EditorBuildSettings.asset"))));
                entries.AddRange(EditorBuildSettings.scenes.Select(s => new SceneEntry { Path = s.path, Enabled = s.enabled }));
            }
            return Check(entries, p => File.Exists(Path.Combine(projectPath, p)));
        }

        /// <summary>画面の下の行に出す「シーン N 件」の N。</summary>
        public static int EnabledCount(Device device, string projectPath) => ForDevice(device, projectPath).Scenes.Count;

        static string ReadText(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : ""; }
            catch (Exception) { return ""; }
        }
    }
}
