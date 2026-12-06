using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace KenChanTools.Builder
{
    public enum ItemState
    {
        Waiting,
        Running,
        Done,
        Failed,
        Canceled,
    }

    /// <summary>この PC でのビルド1本（列1つ）。</summary>
    [Serializable]
    public sealed class QueueItem
    {
        public string deviceId = "";
        public string label = "";
        public BuildKind kind;
        public string outputFolder = "";
        public ItemState state = ItemState.Waiting;
        /// <summary>失敗・中止の理由の1行。</summary>
        public string message = "";
        /// <summary>できた物の場所（ファイルかフォルダ）。</summary>
        public string artifactPath = "";
        public long startedTicks;
        public long endedTicks;

        public bool IsFinished => state == ItemState.Done || state == ItemState.Failed || state == ItemState.Canceled;

        public TimeSpan Elapsed
        {
            get
            {
                if (startedTicks == 0) return TimeSpan.Zero;
                var end = endedTicks != 0 ? endedTicks : DateTime.UtcNow.Ticks;
                return TimeSpan.FromTicks(Math.Max(0, end - startedTicks));
            }
        }
    }

    /// <summary>
    /// この PC での一連のビルド。デバイスを切り替えると Unity がスクリプトを読み直すので、
    /// 並びと結果はファイル（Library/KenChanToolsBuilder/queue.json）に持ち、読み直しの後に続きから進める。
    /// </summary>
    [Serializable]
    public sealed class LocalBuildQueue
    {
        public const string RelativePath = "Library/KenChanToolsBuilder/queue.json";

        public List<QueueItem> items = new List<QueueItem>();
        public string productName = "";
        public string version = "";
        public string commit = "";
        public bool dirty;
        /// <summary>始めたときに開いていたデバイス。最後にここへ戻す。</summary>
        public string originalDeviceId = "";
        public int originalTarget;
        public int originalGroup;
        public string originalProfilePath = "";
        /// <summary>始めた Unity の起動（プロセスの番号と起動時刻）。開き直した後に、途中の物を勝手に続けないために使う。</summary>
        public string editorRun = "";

        /// <summary>今の Unity の起動を表す文字。スクリプトを読み直しても変わらず、開き直すと変わる。</summary>
        public static string CurrentEditorRun()
        {
            using var p = System.Diagnostics.Process.GetCurrentProcess();
            return p.Id + "@" + p.StartTime.ToUniversalTime().Ticks;
        }
        /// <summary>全部終わり、元のデバイスへ戻した（戻し始めた）。</summary>
        public bool finished;

        public bool HasWork => items.Any(i => !i.IsFinished);
        public QueueItem Running => items.FirstOrDefault(i => i.state == ItemState.Running);
        public QueueItem NextWaiting => items.FirstOrDefault(i => i.state == ItemState.Waiting);

        /// <summary>
        /// ビルドする順番。今開いているデバイスを先にし、残りは画面の並び順で続ける（切り替えの回数を減らす）。
        /// </summary>
        public static List<string> Order(IList<string> checkedInColumnOrder, string currentId)
        {
            var list = new List<string>();
            if (currentId != null && checkedInColumnOrder.Contains(currentId)) list.Add(currentId);
            foreach (var id in checkedInColumnOrder)
                if (!list.Contains(id)) list.Add(id);
            return list;
        }

        /// <summary>待っている列を外す（このビルドを中止）。動いている列は外せない。</summary>
        public bool CancelWaiting(string deviceId)
        {
            var item = items.FirstOrDefault(i => i.deviceId == deviceId && i.state == ItemState.Waiting);
            if (item == null) return false;
            item.state = ItemState.Canceled;
            item.message = "中止した";
            item.endedTicks = DateTime.UtcNow.Ticks;
            return true;
        }

        public void CancelAllWaiting(string message)
        {
            foreach (var i in items.Where(i => i.state == ItemState.Waiting))
            {
                i.state = ItemState.Canceled;
                i.message = message;
                i.endedTicks = DateTime.UtcNow.Ticks;
            }
        }

        // --- 保存 ---

        public static string PathFor(string projectPath) => Path.Combine(projectPath, RelativePath);

        public static LocalBuildQueue Load(string projectPath)
        {
            var path = PathFor(projectPath);
            if (!File.Exists(path)) return null;
            try { return JsonUtility.FromJson<LocalBuildQueue>(File.ReadAllText(path)); }
            catch (Exception) { return null; }
        }

        public void Save(string projectPath)
        {
            var path = PathFor(projectPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(this, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static void Delete(string projectPath)
        {
            var path = PathFor(projectPath);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
