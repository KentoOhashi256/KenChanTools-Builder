using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace KenChanTools.Builder
{
    /// <summary>
    /// 今開いているプロジェクトの Git の状態。Git で管理されていない・Git のコマンドが無いときは IsRepo が false。
    /// 送り先（remote）の住所は読まない・残さない。
    /// </summary>
    public sealed class GitInfo
    {
        public bool IsRepo;
        public string Root;
        public string Branch = "";
        public string Commit = "";
        /// <summary>コミットしていない変更（未追跡のファイルを含む）がある。</summary>
        public bool Dirty;
        /// <summary>push していないコミットがある。追跡するブランチが無い場合も true。</summary>
        public bool Unpushed;

        public bool HasLocalChanges => Dirty || Unpushed;

        public static GitInfo NotRepo => new GitInfo { IsRepo = false };

        /// <summary>startDirectory から上へ .git を探す（フォルダでもファイルでもよい）。</summary>
        public static string FindRoot(string startDirectory)
        {
            var dir = new DirectoryInfo(startDirectory);
            while (dir != null)
            {
                var dotGit = Path.Combine(dir.FullName, ".git");
                if (Directory.Exists(dotGit) || File.Exists(dotGit)) return dir.FullName;
                dir = dir.Parent;
            }
            return null;
        }

        public static GitInfo Read(string projectPath)
        {
            var root = FindRoot(projectPath);
            if (root == null) return NotRepo;
            var head = Run(root, "rev-parse HEAD");
            if (head == null) return NotRepo; // Git のコマンドが無い・まだコミットが無い
            var info = new GitInfo { IsRepo = true, Root = root, Commit = head.Trim() };
            info.Branch = (Run(root, "rev-parse --abbrev-ref HEAD") ?? "").Trim();
            info.Dirty = ParseDirty(Run(root, "status --porcelain --untracked-files=normal") ?? "");
            var ahead = Run(root, "rev-list --count @{u}..HEAD");
            info.Unpushed = ParseUnpushed(ahead);
            return info;
        }

        /// <summary>git status --porcelain の出力に1行でもあれば変更あり。</summary>
        public static bool ParseDirty(string porcelain)
        {
            if (string.IsNullOrEmpty(porcelain)) return false;
            foreach (var line in porcelain.Split('\n'))
                if (line.Trim().Length > 0) return true;
            return false;
        }

        /// <summary>git rev-list --count @{u}..HEAD の出力。追跡するブランチが無い（null）なら、push していないとみなす。</summary>
        public static bool ParseUnpushed(string revListCount)
        {
            if (revListCount == null) return true;
            return int.TryParse(revListCount.Trim(), out var n) ? n > 0 : true;
        }

        /// <summary>git を呼んで標準出力を返す。失敗したら null。</summary>
        internal static string Run(string workDir, string args, int timeoutMs = 10000)
        {
            try
            {
                var psi = new ProcessStartInfo("git", "-c core.quotepath=false " + args)
                {
                    WorkingDirectory = workDir,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };
                using var p = Process.Start(psi);
                if (p == null) return null;
                var stdout = p.StandardOutput.ReadToEndAsync();
                p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch (Exception) { }
                    return null;
                }
                return p.ExitCode == 0 ? stdout.Result : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
