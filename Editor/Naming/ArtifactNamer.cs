using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace KenChanTools.Builder
{
    public enum BuildKind
    {
        Development,
        Release,
    }

    /// <summary>
    /// できるファイルの名前を決める。形は &lt;名前&gt;_Ver&lt;版&gt;_&lt;対象&gt;_&lt;dev|rel&gt;_&lt;コミット7桁&gt;[-dirty]。
    /// この PC・ビルドサーバー・自動ビルドで同じ決まりを使う。
    /// </summary>
    public static class ArtifactNamer
    {
        public const string NoGit = "nogit";

        public static string KindTag(BuildKind kind) => kind == BuildKind.Development ? "dev" : "rel";

        /// <summary>拡張子を除いた名前。</summary>
        public static string BaseName(string product, string version, string device, BuildKind kind, string commit, bool dirty)
        {
            var sb = new StringBuilder();
            sb.Append(Clean(product, "Game"));
            sb.Append("_Ver").Append(Clean(version, "0"));
            sb.Append('_').Append(Clean(device, "Device"));
            sb.Append('_').Append(KindTag(kind));
            sb.Append('_').Append(ShortCommit(commit));
            if (dirty && ShortCommit(commit) != NoGit) sb.Append("-dirty");
            return sb.ToString();
        }

        /// <summary>コミットの7桁。Git で管理されていなければ nogit。</summary>
        public static string ShortCommit(string commit)
        {
            if (string.IsNullOrWhiteSpace(commit)) return NoGit;
            commit = commit.Trim();
            foreach (var c in commit)
                if (!Uri.IsHexDigit(c)) return NoGit;
            return commit.Length > 7 ? commit.Substring(0, 7).ToLowerInvariant() : commit.ToLowerInvariant();
        }

        /// <summary>
        /// ファイル名に使えない文字・空白・区切りの "_" 以外の記号を "-" にする。日本語はそのまま残す。
        /// </summary>
        public static string Clean(string value, string fallback)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            var invalid = new HashSet<char>(Path.GetInvalidFileNameChars()) { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };
            var sb = new StringBuilder();
            foreach (var c in value.Trim())
            {
                if (invalid.Contains(c) || char.IsWhiteSpace(c) || char.IsControl(c) || c == '_') sb.Append('-');
                else sb.Append(c);
            }
            var s = sb.ToString();
            while (s.Contains("--")) s = s.Replace("--", "-");
            s = s.Trim('-', '.');
            return s.Length == 0 ? fallback : s;
        }

        /// <summary>
        /// 同じ名前があれば _2・_3 … を付けて、上書きしない名前を返す。exists には、名前（拡張子込み）を渡して有無を返す関数を渡す。
        /// </summary>
        public static string Unique(string baseName, string extension, Func<string, bool> exists)
        {
            extension ??= "";
            var name = baseName + extension;
            if (!exists(name)) return name;
            for (var i = 2; i < 10000; i++)
            {
                name = baseName + "_" + i + extension;
                if (!exists(name)) return name;
            }
            throw new IOException("同じ名前のファイルが多すぎます: " + baseName);
        }
    }
}
