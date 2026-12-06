using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace KenChanTools.Builder
{
    /// <summary>デバイスの列1つ分の、前回の値。</summary>
    [Serializable]
    public sealed class ColumnPrefs
    {
        public string deviceId = "";
        public bool enabled;
        public BuildKind kind = BuildKind.Development;
        /// <summary>この PC の出力先のフォルダ。空ならプロジェクトの隣の Builds。</summary>
        public string outputFolder = "";
    }

    /// <summary>
    /// その人の PC にだけ残す値（プロジェクトの外）。2回目からは、開いて「ビルド開始」を押すだけで済むようにする。
    /// </summary>
    [Serializable]
    public sealed class UserPrefs
    {
        public List<ColumnPrefs> columns = new List<ColumnPrefs>();
        /// <summary>一度でも保存したか。初めて開いたときの既定値を入れるかの判断に使う。</summary>
        public bool initialized;

        public ColumnPrefs Get(string deviceId) => columns.FirstOrDefault(c => c.deviceId == deviceId);

        public ColumnPrefs GetOrAdd(string deviceId)
        {
            var c = Get(deviceId);
            if (c != null) return c;
            c = new ColumnPrefs { deviceId = deviceId };
            columns.Add(c);
            return c;
        }

        /// <summary>
        /// 初めて開いたとき: 今のデバイスで使える物を1つだけチェックし、種類は Development にする。
        /// usableIds は使えるデバイスの ID（画面の並び順）。
        /// </summary>
        public void ApplyFirstRunDefaults(IList<string> usableIds, string currentId)
        {
            if (initialized) return;
            columns.Clear();
            var pick = usableIds.Contains(currentId) ? currentId : usableIds.FirstOrDefault();
            foreach (var id in usableIds)
                columns.Add(new ColumnPrefs { deviceId = id, enabled = id == pick, kind = BuildKind.Development });
            initialized = true;
        }

        public static string DefaultOutputFolder(string projectPath)
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(projectPath).TrimEnd('/', '\\')) ?? projectPath;
            return Path.Combine(parent, "Builds");
        }

        // --- 保存場所 ---

        internal static string BaseFolder
        {
            get
            {
                if (Application.platform == RuntimePlatform.OSXEditor)
                    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Library", "Application Support", "KenChanTools", "Builder");
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KenChanTools", "Builder");
            }
        }

        /// <summary>テストで差し替える。</summary>
        internal static string FolderOverride;

        static string Folder => FolderOverride ?? BaseFolder;

        internal static string FileFor(string projectPath)
        {
            using var sha = SHA1.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(projectPath).TrimEnd('/', '\\').ToLowerInvariant()));
            return Path.Combine(Folder, "projects", string.Concat(hash.Take(8).Select(b => b.ToString("x2"))) + ".json");
        }

        public static UserPrefs Load(string projectPath)
        {
            var path = FileFor(projectPath);
            if (!File.Exists(path)) return new UserPrefs();
            try { return JsonUtility.FromJson<UserPrefs>(File.ReadAllText(path)) ?? new UserPrefs(); }
            catch (Exception) { return new UserPrefs(); }
        }

        public void Save(string projectPath)
        {
            var path = FileFor(projectPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(this, true));
        }
    }
}
