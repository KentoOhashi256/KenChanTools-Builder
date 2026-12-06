using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace KenChanTools.Builder
{
    /// <summary>
    /// KenChanTools Builder の画面。タブは「ビルド」と「自動ビルド」。
    /// 「ビルド」はデバイスごとの縦の列で選び、「ビルド開始」で全部を続けてビルドする。
    /// </summary>
    public sealed class BuilderWindow : EditorWindow
    {
        const string StylePath = "Packages/com.kenchantools.builder/Editor/UI/BuilderWindow.uss";
        const float ColumnWidth = 176f;
        const string ThisPc = "この PC";

        enum Tab { Build, Auto }

        Tab tab = Tab.Build;
        List<Device> devices = new List<Device>();
        UserPrefs prefs;
        ProjectConfig config;
        string currentId;
        bool narrow;

        VisualElement body;
        Button buildButton;
        Label sceneCount;
        VisualElement columnsHost;

        static string ProjectPath => Path.GetDirectoryName(Application.dataPath);

        [MenuItem("KenChanTools/Builder")]
        public static void Open()
        {
            var w = GetWindow<BuilderWindow>();
            w.titleContent = new GUIContent("KenChanTools Builder");
            w.minSize = new Vector2(380, 300);
            w.Show();
        }

        void OnEnable()
        {
            LocalBuilder.Changed += OnQueueChanged;
            EditorApplication.projectChanged += OnProjectChanged;
        }

        void OnDisable()
        {
            LocalBuilder.Changed -= OnQueueChanged;
            EditorApplication.projectChanged -= OnProjectChanged;
        }

        void OnQueueChanged() => Rebuild();
        void OnProjectChanged() => RebuildIfDevicesChanged();
        void OnFocus() => RebuildIfDevicesChanged();

        /// <summary>Build Profile を足した・モジュールを入れたなど、列が変わったときだけ作り直す。</summary>
        void RebuildIfDevicesChanged()
        {
            if (rootVisualElement.childCount == 0 || tab != Tab.Build || LocalBuildQueue.Load(ProjectPath) != null) return;
            if (DeviceSignature(DeviceCatalog.List()) != DeviceSignature(devices)) Rebuild();
            else if (buildButton != null && sceneCount != null && sceneCount.panel != null) { RefreshFooter(); RefreshNames(); }
        }

        static string DeviceSignature(IEnumerable<Device> list) => string.Join("|", list.Select(d => d.Id + ":" + d.Label + ":" + d.Unavailable));

        public void CreateGUI()
        {
            rootVisualElement.schedule.Execute(RefreshRunning).Every(1000);
            Rebuild();
        }

        // --- 全体 ---

        void Rebuild()
        {
            var root = rootVisualElement;
            root.Clear();
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (style != null && !root.styleSheets.Contains(style)) root.styleSheets.Add(style);
            root.AddToClassList("kb-root");

            var tabs = new VisualElement();
            tabs.AddToClassList("kb-tabs");
            tabs.Add(TabButton("ビルド", Tab.Build));
            tabs.Add(TabButton("自動ビルド", Tab.Auto));
            root.Add(tabs);

            body = new VisualElement();
            body.AddToClassList("kb-body");
            root.Add(body);

            if (tab == Tab.Auto) { BuildAutoTab(); return; }
            var q = LocalBuildQueue.Load(ProjectPath);
            if (q != null) BuildRunning(q);
            else BuildSettings();
        }

        Button TabButton(string text, Tab t)
        {
            var b = new Button(() => { tab = t; Rebuild(); }) { text = text };
            b.AddToClassList("kb-tab");
            if (tab == t) b.AddToClassList("kb-tab--selected");
            return b;
        }

        // --- 「ビルド」タブ: 設定 ---

        void LoadState()
        {
            devices = DeviceCatalog.List();
            currentId = DeviceCatalog.CurrentId(devices);
            prefs = UserPrefs.Load(ProjectPath);
            config = ProjectConfig.Load(ProjectPath);
            if (!prefs.initialized)
            {
                prefs.ApplyFirstRunDefaults(devices.Where(d => d.Usable).Select(d => d.Id).ToList(), currentId);
                prefs.Save(ProjectPath);
            }
            // 使えなくなった列のチェックは外して見せる（保存はしない）
            foreach (var d in devices.Where(d => !d.Usable))
            {
                var c = prefs.Get(d.Id);
                if (c != null) c.enabled = false;
            }
        }

        string ProductName => string.IsNullOrWhiteSpace(config.productName) ? PlayerSettings.productName : config.productName;

        void BuildSettings()
        {
            LoadState();

            // 上の行: 製品名とバージョン
            var top = new VisualElement();
            top.AddToClassList("kb-top");
            var product = new TextField("製品名") { value = ProductName, isDelayed = true };
            product.AddToClassList("kb-product");
            product.RegisterValueChangedCallback(e =>
            {
                var v = e.newValue?.Trim() ?? "";
                config.productName = v == PlayerSettings.productName ? "" : v;
                // 既定（Product Name のまま）ならファイルを作らない
                if (config.productName.Length > 0 || File.Exists(ProjectConfig.PathFor(ProjectPath))) config.Save(ProjectPath);
                RefreshNames();
            });
            top.Add(product);
            var version = new Label("バージョン  " + (string.IsNullOrEmpty(PlayerSettings.bundleVersion) ? "-" : PlayerSettings.bundleVersion));
            version.AddToClassList("kb-version");
            version.tooltip = "Player Settings の Version";
            top.Add(version);
            body.Add(top);

            // デバイスの列
            var scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal);
            scroll.AddToClassList("kb-scroll");
            columnsHost = new VisualElement();
            columnsHost.AddToClassList("kb-columns");
            foreach (var d in devices) columnsHost.Add(Column(d));
            MarkFirst(columnsHost);
            scroll.Add(columnsHost);
            body.Add(scroll);
            body.RegisterCallback<GeometryChangedEvent>(_ => UpdateNarrow());

            // 下の行
            var bottom = new VisualElement();
            bottom.AddToClassList("kb-bottom");
            sceneCount = new Label();
            sceneCount.AddToClassList("kb-secondary");
            bottom.Add(sceneCount);
            var openScenes = new Button(OpenSceneList) { text = "シーン一覧を開く" };
            openScenes.AddToClassList("kb-link");
            bottom.Add(openScenes);
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            bottom.Add(spacer);
            buildButton = new Button(StartBuild);
            buildButton.AddToClassList("kb-primary");
            bottom.Add(buildButton);
            body.Add(bottom);

            RefreshFooter();
            UpdateNarrow();
        }

        VisualElement Column(Device d)
        {
            var c = prefs.GetOrAdd(d.Id);
            var col = new VisualElement();
            col.AddToClassList("kb-column");
            col.userData = d.Id;
            if (!c.enabled) col.AddToClassList("kb-column--off");

            var header = new VisualElement();
            header.AddToClassList("kb-column-header");
            var check = new Toggle { value = c.enabled && d.Usable };
            check.AddToClassList("kb-check");
            check.SetEnabled(d.Usable);
            header.Add(check);
            var title = new Label(d.Label);
            title.AddToClassList("kb-device");
            header.Add(title);
            col.Add(header);
            if (d.IsProfile)
            {
                var tag = new Label("Build Profile");
                tag.AddToClassList("kb-tag");
                col.Add(tag);
            }

            if (!d.Usable)
            {
                col.AddToClassList("kb-column--off");
                var reason = new Label(d.Unavailable);
                reason.AddToClassList("kb-reason");
                col.Add(reason);
                return col;
            }

            var fields = new VisualElement();
            fields.AddToClassList("kb-fields");
            col.Add(fields);

            check.RegisterValueChangedCallback(e =>
            {
                var cur = prefs.GetOrAdd(d.Id);
                cur.enabled = e.newValue;
                col.EnableInClassList("kb-column--off", !cur.enabled);
                prefs.Save(ProjectPath);
                RefreshFooter();
                UpdateNarrow();
            });

            fields.Add(Caption("ビルドの種類"));
            var kind = new DropdownField(new List<string> { "Development", "Release" }, c.kind == BuildKind.Development ? 0 : 1);
            kind.AddToClassList("kb-field");
            kind.RegisterValueChangedCallback(e =>
            {
                prefs.GetOrAdd(d.Id).kind = e.newValue == "Release" ? BuildKind.Release : BuildKind.Development;
                prefs.Save(ProjectPath);
                RefreshNames();
            });
            fields.Add(kind);

            fields.Add(Caption("ビルドサーバー"));
            var server = new DropdownField(new List<string> { ThisPc }, 0);
            server.AddToClassList("kb-field");
            server.tooltip = "ほかの PC をビルドサーバーにすると、ここに並びます";
            fields.Add(server);

            fields.Add(Caption("ビルド元"));
            fields.Add(Value("今開いている状態"));

            fields.Add(Caption("出力先"));
            var outRow = new VisualElement();
            outRow.AddToClassList("kb-out-row");
            var folder = string.IsNullOrEmpty(c.outputFolder) ? UserPrefs.DefaultOutputFolder(ProjectPath) : c.outputFolder;
            var outLabel = Value(ShortPath(folder));
            outLabel.tooltip = folder;
            outLabel.AddToClassList("kb-out-path");
            outRow.Add(outLabel);
            var change = new Button(() =>
            {
                var picked = EditorUtility.OpenFolderPanel("出力先を選択", folder, "");
                if (string.IsNullOrEmpty(picked)) return;
                prefs.GetOrAdd(d.Id).outputFolder = picked;
                prefs.Save(ProjectPath);
                folder = picked;
                outLabel.text = ShortPath(picked);
                outLabel.tooltip = picked;
            }) { text = "変更" };
            change.AddToClassList("kb-small-button");
            outRow.Add(change);
            fields.Add(outRow);

            fields.Add(Caption("ファイル名"));
            var name = Value("");
            name.AddToClassList("kb-filename");
            name.userData = d;
            fields.Add(name);
            SetFileName(name, d, c);

            return col;
        }

        static void MarkFirst(VisualElement host)
        {
            if (host.childCount > 0) host[0].AddToClassList("kb-column--first");
        }

        static Label Caption(string text)
        {
            var l = new Label(text);
            l.AddToClassList("kb-caption");
            return l;
        }

        static Label Value(string text)
        {
            var l = new Label(text);
            l.AddToClassList("kb-value");
            return l;
        }

        GitInfo gitCache;
        double gitCacheAt;

        GitInfo Git
        {
            get
            {
                if (gitCache == null || EditorApplication.timeSinceStartup - gitCacheAt > 5)
                {
                    gitCache = GitInfo.Read(ProjectPath);
                    gitCacheAt = EditorApplication.timeSinceStartup;
                }
                return gitCache;
            }
        }

        void SetFileName(Label label, Device d, ColumnPrefs c)
        {
            var git = Git;
            var name = ArtifactNamer.BaseName(ProductName, PlayerSettings.bundleVersion, d.Label, c.kind, git.IsRepo ? git.Commit : null, git.IsRepo && git.Dirty);
            if (d.Target == BuildTarget.Android) name += EditorUserBuildSettings.buildAppBundle ? ".aab" : ".apk";
            label.text = name;
            label.tooltip = name;
        }

        void RefreshNames()
        {
            if (columnsHost == null) return;
            columnsHost.Query<Label>(className: "kb-filename").ForEach(l =>
            {
                if (l.userData is Device d) SetFileName(l, d, prefs.GetOrAdd(d.Id));
            });
        }

        List<string> CheckedIds() => devices.Where(d => d.Usable && prefs.GetOrAdd(d.Id).enabled).Select(d => d.Id).ToList();

        void RefreshFooter()
        {
            var ids = CheckedIds();
            buildButton.text = $"ビルド開始 ({ids.Count})";
            buildButton.SetEnabled(ids.Count > 0);
            // シーンの数は、チェックした列（無ければ今のデバイス）で数える
            var d = devices.FirstOrDefault(x => ids.Contains(x.Id) && !x.IsProfile)
                    ?? devices.FirstOrDefault(x => ids.Contains(x.Id))
                    ?? devices.FirstOrDefault(x => x.Id == currentId)
                    ?? devices.FirstOrDefault();
            if (d == null) { sceneCount.text = ""; return; }
            var r = SceneCheck.ForDevice(d, ProjectPath);
            sceneCount.text = $"シーン {r.Scenes.Count} 件";
            sceneCount.EnableInClassList("kb-error", !r.Ok);
            sceneCount.tooltip = r.Problem ?? string.Join("\n", r.Scenes);
            if (!r.Ok) sceneCount.text += "（" + r.Problem + "）";
        }

        void UpdateNarrow()
        {
            if (columnsHost == null) return;
            var visible = devices.Count;
            var need = visible * ColumnWidth + 24;
            var width = body.resolvedStyle.width;
            if (float.IsNaN(width) || width <= 0) return;
            var isNarrow = width < need;
            if (isNarrow == narrow && columnsHost.ClassListContains("kb-columns--narrow") == narrow) return;
            narrow = isNarrow;
            columnsHost.EnableInClassList("kb-columns--narrow", narrow);
        }

        static void OpenSceneList()
        {
            if (!EditorApplication.ExecuteMenuItem("File/Build Profiles"))
                EditorApplication.ExecuteMenuItem("File/Build Settings...");
        }

        void StartBuild()
        {
            var ids = CheckedIds();
            if (ids.Count == 0) return;
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("ビルドできません", "Play モードを終えてから、ビルドを開始してください。", "OK");
                return;
            }
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            LocalBuilder.Start(devices, prefs, ProductName, ids);
            Rebuild();
        }

        // --- 「ビルド」タブ: ビルド中 ---

        void BuildRunning(LocalBuildQueue q)
        {
            var scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal);
            scroll.AddToClassList("kb-scroll");
            var host = new VisualElement();
            host.AddToClassList("kb-columns");
            foreach (var item in q.items) host.Add(RunningColumn(item));
            MarkFirst(host);
            scroll.Add(host);
            body.Add(scroll);

            var bottom = new VisualElement();
            bottom.AddToClassList("kb-bottom");
            var status = new Label(q.finished
                ? Summary(q)
                : "ビルド中は Unity を操作できません。1本ごとに画面が更新されます。");
            status.AddToClassList("kb-secondary");
            status.name = "kb-status";
            bottom.Add(status);
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            bottom.Add(spacer);
            if (q.finished)
            {
                var back = new Button(() => { LocalBuilder.Dismiss(); Rebuild(); }) { text = "設定に戻る" };
                back.AddToClassList("kb-primary");
                bottom.Add(back);
            }
            body.Add(bottom);
        }

        static string Summary(LocalBuildQueue q)
        {
            var done = q.items.Count(i => i.state == ItemState.Done);
            var failed = q.items.Count(i => i.state == ItemState.Failed);
            var canceled = q.items.Count(i => i.state == ItemState.Canceled);
            var parts = new List<string> { $"完了 {done} 件" };
            if (failed > 0) parts.Add($"失敗 {failed} 件");
            if (canceled > 0) parts.Add($"中止 {canceled} 件");
            return string.Join("・", parts);
        }

        VisualElement RunningColumn(QueueItem item)
        {
            var col = new VisualElement();
            col.AddToClassList("kb-column");
            col.userData = item.deviceId;

            var title = new Label(item.label);
            title.AddToClassList("kb-device");
            col.Add(title);
            col.Add(Value($"{ThisPc}・{KindCheck.Label(item.kind)}"));
            var source = Value("今開いている状態");
            source.AddToClassList("kb-secondary");
            col.Add(source);

            var state = new Label(StateText(item));
            state.AddToClassList("kb-state");
            if (item.state == ItemState.Failed) state.AddToClassList("kb-error");
            if (item.state == ItemState.Done) state.AddToClassList("kb-ok");
            col.Add(state);

            var bar = new VisualElement();
            bar.AddToClassList("kb-bar");
            var fill = new VisualElement();
            fill.AddToClassList("kb-bar-fill");
            fill.style.width = Length.Percent(item.state == ItemState.Waiting ? 0 : item.state == ItemState.Running ? 50 : 100);
            if (item.state == ItemState.Failed) fill.AddToClassList("kb-bar-fill--error");
            if (item.state == ItemState.Canceled) fill.AddToClassList("kb-bar-fill--off");
            bar.Add(fill);
            col.Add(bar);

            var stage = Value(item.state == ItemState.Waiting ? "順番待ち" : "段階: ビルド");
            stage.AddToClassList("kb-secondary");
            col.Add(stage);
            var time = Value(FormatElapsed(item.Elapsed));
            time.AddToClassList("kb-secondary");
            time.AddToClassList("kb-elapsed");
            time.userData = item;
            col.Add(time);

            switch (item.state)
            {
                case ItemState.Waiting:
                    var cancel = new Button(() => { LocalBuilder.CancelWaiting(item.deviceId); Rebuild(); }) { text = "このビルドを中止" };
                    cancel.AddToClassList("kb-small-button");
                    col.Add(cancel);
                    break;
                case ItemState.Running:
                    var hint = Value("中止は、Unity の進み具合の画面の Cancel から");
                    hint.AddToClassList("kb-secondary");
                    hint.AddToClassList("kb-small");
                    col.Add(hint);
                    break;
                case ItemState.Done:
                    var open = new Button(() => EditorUtility.RevealInFinder(item.artifactPath)) { text = "フォルダを開く" };
                    open.AddToClassList("kb-small-button");
                    col.Add(open);
                    break;
                case ItemState.Failed:
                    var reason = new Label(item.message);
                    reason.AddToClassList("kb-reason");
                    col.Add(reason);
                    var log = new Button(() => EditorUtility.RevealInFinder(Application.consoleLogPath)) { text = "ログの場所" };
                    log.AddToClassList("kb-small-button");
                    col.Add(log);
                    break;
                case ItemState.Canceled:
                    var c = new Label(item.message);
                    c.AddToClassList("kb-secondary");
                    col.Add(c);
                    break;
            }
            return col;
        }

        static string StateText(QueueItem item)
        {
            switch (item.state)
            {
                case ItemState.Waiting: return "待機中";
                case ItemState.Running: return "ビルド中";
                case ItemState.Done: return "完了";
                case ItemState.Failed: return "失敗";
                default: return "中止";
            }
        }

        static string FormatElapsed(TimeSpan t)
        {
            if (t == TimeSpan.Zero) return "";
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
        }

        void RefreshRunning()
        {
            rootVisualElement.Query<Label>(className: "kb-elapsed").ForEach(l =>
            {
                if (l.userData is QueueItem item && item.state == ItemState.Running) l.text = FormatElapsed(item.Elapsed);
            });
        }

        // --- 「自動ビルド」タブ ---

        void BuildAutoTab()
        {
            var heading = new Label("対象のブランチに push するたびにビルド");
            heading.AddToClassList("kb-heading");
            body.Add(heading);
            var none = new Label("ビルドサーバーがまだありません。自動ビルドには、先にビルドサーバーを登録します。");
            none.AddToClassList("kb-value");
            none.style.whiteSpace = WhiteSpace.Normal;
            body.Add(none);
            var later = new Label("ビルドサーバーの登録は、この版ではまだ使えません。");
            later.AddToClassList("kb-secondary");
            body.Add(later);
        }

        static string ShortPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            var parts = path.Replace('\\', '/').TrimEnd('/').Split('/');
            return parts.Length <= 2 ? path : "…/" + parts[parts.Length - 2] + "/" + parts[parts.Length - 1];
        }
    }
}
