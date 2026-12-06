using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace KenChanTools.Builder
{
    /// <summary>
    /// この PC でのビルドを1本ずつ進める。1本終わるごとに Unity へ制御を返し、画面を描き直してから次へ進む。
    /// デバイスの切り替えでスクリプトが読み直されても、queue.json から続ける。
    /// </summary>
    [InitializeOnLoad]
    public static class LocalBuilder
    {
        /// <summary>1本終わってから次を始めるまでの間（秒）。この間に画面が描き直され、待っている列を中止できる。</summary>
        const double GapSeconds = 1.5;

        /// <summary>画面が描き直しに使う。queue.json を書いたときに呼ぶ。</summary>
        public static event Action Changed;

        /// <summary>
        /// 試験用: 種類の取り違えをわざと起こす（Profile の写しに逆の種類を入れる）。完了の条件 2 の確かめに使う。
        /// </summary>
        internal static bool DebugFlipKind;

        static string ProjectPath => Path.GetDirectoryName(Application.dataPath);
        static double nextStepAt;
        static bool scheduled;

        static LocalBuilder()
        {
            // スクリプトの読み直しの後、続きがあれば進める
            EditorApplication.delayCall += Resume;
        }

        static void Resume()
        {
            var q = LocalBuildQueue.Load(ProjectPath);
            if (q == null || q.finished) return;
            if (q.editorRun != LocalBuildQueue.CurrentEditorRun())
            {
                // Unity を開き直した。途中の物は勝手に続けない
                var running = q.Running;
                if (running != null)
                {
                    running.state = ItemState.Failed;
                    running.message = "Unity が途中で終了した";
                    running.endedTicks = DateTime.UtcNow.Ticks;
                }
                q.CancelAllWaiting("Unity を開き直したので中止した");
                q.finished = true;
                Save(q);
                return;
            }
            if (q.Running != null)
            {
                // ビルドの途中で読み直しが起きることは無いはず。起きたら失敗として次へ進む
                q.Running.state = ItemState.Failed;
                q.Running.message = "ビルドの途中で Unity がスクリプトを読み直した";
                q.Running.endedTicks = DateTime.UtcNow.Ticks;
                Save(q);
            }
            Schedule(0.2);
        }

        public static bool IsBusy
        {
            get
            {
                var q = LocalBuildQueue.Load(ProjectPath);
                return q != null && !q.finished;
            }
        }

        /// <summary>
        /// ビルドを始める。checkedIds は、チェックした列の ID（画面の並び順）。
        /// </summary>
        public static LocalBuildQueue Start(IList<Device> devices, UserPrefs prefs, string productName, IList<string> checkedIds)
        {
            var projectPath = ProjectPath;
            var git = GitInfo.Read(projectPath);
            var currentId = DeviceCatalog.CurrentId(devices);
            var active = BuildProfile.GetActiveBuildProfile();
            var q = new LocalBuildQueue
            {
                productName = productName,
                version = PlayerSettings.bundleVersion,
                commit = git.IsRepo ? git.Commit : "",
                dirty = git.IsRepo && git.Dirty,
                originalDeviceId = currentId ?? "",
                originalTarget = (int)EditorUserBuildSettings.activeBuildTarget,
                originalGroup = (int)BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget),
                originalProfilePath = active != null ? AssetDatabase.GetAssetPath(active) : "",
                editorRun = LocalBuildQueue.CurrentEditorRun(),
            };
            foreach (var id in LocalBuildQueue.Order(checkedIds, currentId))
            {
                var d = devices.FirstOrDefault(x => x.Id == id);
                var c = prefs.GetOrAdd(id);
                q.items.Add(new QueueItem
                {
                    deviceId = id,
                    label = d != null ? d.Label : id,
                    kind = c.kind,
                    outputFolder = string.IsNullOrEmpty(c.outputFolder) ? UserPrefs.DefaultOutputFolder(projectPath) : c.outputFolder,
                });
            }
            Save(q);
            Schedule(0.2);
            return q;
        }

        /// <summary>待っている列を外す。</summary>
        public static void CancelWaiting(string deviceId)
        {
            var q = LocalBuildQueue.Load(ProjectPath);
            if (q == null) return;
            if (q.CancelWaiting(deviceId)) Save(q);
        }

        /// <summary>結果を閉じて、設定の画面へ戻る。</summary>
        public static void Dismiss()
        {
            var q = LocalBuildQueue.Load(ProjectPath);
            if (q != null && !q.finished) return;
            LocalBuildQueue.Delete(ProjectPath);
            Changed?.Invoke();
        }

        /// <summary>画面を使わずに、最後まで続けてビルドする（コマンドから使う）。</summary>
        public static LocalBuildQueue RunAllNow()
        {
            LocalBuildQueue q;
            while ((q = LocalBuildQueue.Load(ProjectPath)) != null && !q.finished)
                Step(q);
            return q;
        }

        static void Schedule(double delay)
        {
            nextStepAt = EditorApplication.timeSinceStartup + delay;
            if (scheduled) return;
            scheduled = true;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < nextStepAt) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= Tick;
            scheduled = false;
            var q = LocalBuildQueue.Load(ProjectPath);
            if (q == null || q.finished) return;
            Step(q);
            q = LocalBuildQueue.Load(ProjectPath);
            if (q != null && !q.finished) Schedule(GapSeconds);
        }

        /// <summary>1本ビルドする。待っている物が無ければ、元のデバイスへ戻して終える。</summary>
        static void Step(LocalBuildQueue q)
        {
            var item = q.NextWaiting;
            if (item == null)
            {
                Finish(q);
                return;
            }
            item.state = ItemState.Running;
            item.startedTicks = DateTime.UtcNow.Ticks;
            Save(q);

            string error;
            try
            {
                error = BuildOne(q, item);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                error = "ビルドの途中でエラーが起きた: " + e.Message;
            }

            item.endedTicks = DateTime.UtcNow.Ticks;
            if (error == null) item.state = ItemState.Done;
            else if (item.state == ItemState.Canceled) { }
            else
            {
                item.state = ItemState.Failed;
                item.message = error;
            }
            Save(q);

            if (item.state == ItemState.Canceled && q.NextWaiting != null && !Application.isBatchMode)
            {
                var rest = q.items.Count(i => i.state == ItemState.Waiting);
                if (EditorUtility.DisplayDialog("ビルドを中止しました", $"残りのビルド（{rest} 件）も中止しますか？", "残りも中止", "続ける"))
                {
                    q.CancelAllWaiting("中止した");
                    Save(q);
                }
            }
        }

        /// <summary>1本ビルドする。成功なら null、失敗なら理由の1行。</summary>
        static string BuildOne(LocalBuildQueue q, QueueItem item)
        {
            var projectPath = ProjectPath;
            var device = DeviceCatalog.List().FirstOrDefault(d => d.Id == item.deviceId);
            if (device == null) return "デバイスが見つからない（Build Profile を消した？）";
            if (!device.Usable) return device.Unavailable;

            var scenes = SceneCheck.ForDevice(device, projectPath);
            if (!scenes.Ok) return scenes.Problem;

            Directory.CreateDirectory(item.outputFolder);
            var baseName = ArtifactNamer.BaseName(q.productName, q.version, device.Label, item.kind, q.commit, q.dirty);
            var ext = Extension(device);
            var finalName = ArtifactNamer.Unique(baseName, ext, n => File.Exists(Path.Combine(item.outputFolder, n)) || Directory.Exists(Path.Combine(item.outputFolder, n)));
            var finalPath = Path.Combine(item.outputFolder, finalName);

            // 作りかけを正しい名前で残さないよう、仮の名前で作ってから名前を変える
            var workPath = Path.Combine(item.outputFolder, "." + Path.GetFileNameWithoutExtension(finalName) + ".building" + ext);
            DeletePath(workPath);
            var location = device.Target == BuildTarget.StandaloneWindows64 || device.Target == BuildTarget.StandaloneWindows
                ? Path.Combine(workPath, ArtifactNamer.Clean(q.productName, "Game") + ".exe")
                : workPath;

            BuildReport report;
            if (device.IsProfile)
            {
                var asset = AssetDatabase.LoadAssetAtPath<BuildProfile>(device.ProfilePath);
                if (asset == null) return "Build Profile を読めない";
                // コミットされた Profile は書き換えない。写しに、画面で選んだ種類を入れる
                var copy = UnityEngine.Object.Instantiate(asset);
                copy.name = asset.name;
                var wantDev = item.kind == BuildKind.Development;
                if (DebugFlipKind) wantDev = !wantDev;
                var extra = BuildOptions.None;
                if (!SetProfileDevelopment(copy, wantDev) && wantDev) extra |= BuildOptions.Development;
                report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
                {
                    buildProfile = copy,
                    locationPathName = location,
                    options = extra,
                });
            }
            else
            {
                var wantDev = item.kind == BuildKind.Development;
                if (DebugFlipKind) wantDev = !wantDev;
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes.Scenes.ToArray(),
                    target = device.Target,
                    targetGroup = device.Group,
                    locationPathName = location,
                    options = wantDev ? BuildOptions.Development : BuildOptions.None,
                });
            }

            var summary = report.summary;
            if (summary.result == BuildResult.Cancelled)
            {
                DeletePath(workPath);
                item.state = ItemState.Canceled;
                item.message = "中止した";
                return item.message;
            }
            if (summary.result != BuildResult.Succeeded)
            {
                DeletePath(workPath);
                return summary.totalErrors > 0 ? $"ビルドに失敗した（エラー {summary.totalErrors} 件）" : "ビルドに失敗した";
            }
            // 合否は、Unity の戻り値ではなく、できた物と記録で決める
            if (!File.Exists(workPath) && !Directory.Exists(workPath))
                return "ビルドは成功と出たが、できた物が見つからない";
            var mismatch = KindCheck.Mismatch(item.kind, summary.options);
            if (mismatch != null)
            {
                DeletePath(workPath);
                return mismatch;
            }
            if (File.Exists(workPath)) File.Move(workPath, finalPath);
            else Directory.Move(workPath, finalPath);
            item.artifactPath = finalPath;
            return null;
        }

        static string Extension(Device device)
        {
            if (device.Target == BuildTarget.Android) return EditorUserBuildSettings.buildAppBundle ? ".aab" : ".apk";
            return "";
        }

        /// <summary>Build Profile（写し）の Development の設定を変える。項目が無ければ false。</summary>
        internal static bool SetProfileDevelopment(BuildProfile profile, bool development)
        {
            var so = new SerializedObject(profile);
            var p = so.FindProperty("m_PlatformBuildProfile.m_Development");
            if (p == null) return false;
            p.boolValue = development;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        /// <summary>最後に、始めたときのデバイスへ戻す。</summary>
        static void Finish(LocalBuildQueue q)
        {
            q.finished = true;
            Save(q);
            try
            {
                if (!string.IsNullOrEmpty(q.originalProfilePath))
                {
                    var p = AssetDatabase.LoadAssetAtPath<BuildProfile>(q.originalProfilePath);
                    if (p != null && BuildProfile.GetActiveBuildProfile() != p) BuildProfile.SetActiveBuildProfile(p);
                    return;
                }
                if (BuildProfile.GetActiveBuildProfile() != null) BuildProfile.SetActiveBuildProfile(null);
                var target = (BuildTarget)q.originalTarget;
                if (EditorUserBuildSettings.activeBuildTarget != target)
                    EditorUserBuildSettings.SwitchActiveBuildTarget((BuildTargetGroup)q.originalGroup, target);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[KenChanTools Builder] 元のデバイスへ戻せなかった: " + e.Message);
            }
        }

        static void Save(LocalBuildQueue q)
        {
            q.Save(ProjectPath);
            Changed?.Invoke();
        }

        static void DeletePath(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                else if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch (Exception) { }
        }
    }
}
