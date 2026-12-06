using System;
using System.IO;
using UnityEngine;

namespace KenChanTools.Builder
{
    /// <summary>
    /// チームで共有する設定。使う側のプロジェクトの ProjectSettings/KenChanToolsBuilder.json に置き、そのプロジェクトにコミットする。
    /// 秘密の値・送り先・住所は持たない。値を変えたときだけファイルを作る。
    /// </summary>
    [Serializable]
    public sealed class ProjectConfig
    {
        public const string RelativePath = "ProjectSettings/KenChanToolsBuilder.json";

        /// <summary>ファイル名の先頭に付ける名前。空なら Player Settings の Product Name。</summary>
        public string productName = "";

        public static string PathFor(string projectPath) => Path.Combine(projectPath, RelativePath);

        public static ProjectConfig Load(string projectPath)
        {
            var path = PathFor(projectPath);
            if (!File.Exists(path)) return new ProjectConfig();
            try { return JsonUtility.FromJson<ProjectConfig>(File.ReadAllText(path)) ?? new ProjectConfig(); }
            catch (Exception) { return new ProjectConfig(); }
        }

        public void Save(string projectPath)
        {
            var path = PathFor(projectPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(this, true) + "\n");
        }
    }
}
