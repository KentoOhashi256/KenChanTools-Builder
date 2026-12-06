using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace KenChanTools.Builder.Tests
{
    public class SceneAndPrefsTests
    {
        const string EditorBuildSettingsYaml = @"%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!1045 &1
EditorBuildSettings:
  m_ObjectHideFlags: 0
  serializedVersion: 2
  m_Scenes:
  - enabled: 1
    path: Assets/Scenes/Title.unity
    guid: 11111111111111111111111111111111
  - enabled: 0
    path: Assets/Scenes/Debug.unity
    guid: 22222222222222222222222222222222
  - enabled: 1
    path: Assets/Scenes/Gone.unity
    guid: 00000000000000000000000000000000
  m_configObjects: {}
";

        [Test]
        public void ParseYaml_ReadsEnabledAndPath()
        {
            var list = SceneCheck.ParseYaml(EditorBuildSettingsYaml);
            Assert.AreEqual(3, list.Count);
            Assert.AreEqual("Assets/Scenes/Title.unity", list[0].Path);
            Assert.IsTrue(list[0].Enabled);
            Assert.IsFalse(list[1].Enabled);
        }

        [Test]
        public void ParseYaml_EmptyList()
        {
            var list = SceneCheck.ParseYaml("EditorBuildSettings:\n  m_Scenes: []\n  m_configObjects: {}\n");
            Assert.AreEqual(0, list.Count);
        }

        [Test]
        public void Check_FindsMissingScene()
        {
            var files = new HashSet<string> { "Assets/Scenes/Title.unity", "Assets/Scenes/Debug.unity" };
            var r = SceneCheck.Check(SceneCheck.ParseYaml(EditorBuildSettingsYaml), files.Contains);
            Assert.IsFalse(r.Ok);
            CollectionAssert.AreEqual(new[] { "Assets/Scenes/Title.unity" }, r.Scenes);
            CollectionAssert.AreEqual(new[] { "Assets/Scenes/Gone.unity" }, r.Missing);
            StringAssert.Contains("Gone.unity", r.Problem);
        }

        [Test]
        public void Check_EmptyIsProblem()
        {
            var r = SceneCheck.Check(new SceneEntry[0], _ => true);
            Assert.IsFalse(r.Ok);
            Assert.IsNotNull(r.Problem);
        }

        [Test]
        public void Check_MergesDuplicateRows()
        {
            var rows = new[]
            {
                new SceneEntry { Path = "Assets/A.unity", Enabled = true },
                new SceneEntry { Path = "Assets/A.unity", Enabled = true },
            };
            var r = SceneCheck.Check(rows, _ => true);
            Assert.IsTrue(r.Ok);
            Assert.AreEqual(1, r.Scenes.Count);
        }

        [Test]
        public void FirstRun_ChecksOnlyCurrentDevice()
        {
            var prefs = new UserPrefs();
            prefs.ApplyFirstRunDefaults(new[] { "Android", "Windows", "Web" }, "Windows");
            Assert.IsTrue(prefs.initialized);
            Assert.AreEqual(new[] { "Windows" }, prefs.columns.Where(c => c.enabled).Select(c => c.deviceId).ToArray());
            Assert.IsTrue(prefs.columns.All(c => c.kind == BuildKind.Development));
        }

        [Test]
        public void FirstRun_FallsBackToFirstUsable()
        {
            var prefs = new UserPrefs();
            prefs.ApplyFirstRunDefaults(new[] { "Android", "Web" }, "iOS");
            Assert.AreEqual("Android", prefs.columns.Single(c => c.enabled).deviceId);
        }

        [Test]
        public void Prefs_RoundTrip()
        {
            var dir = Path.Combine(Path.GetTempPath(), "kct-builder-test-" + System.Guid.NewGuid().ToString("N"));
            UserPrefs.FolderOverride = dir;
            try
            {
                var project = Path.Combine(dir, "SampleProject");
                var prefs = new UserPrefs { initialized = true };
                var c = prefs.GetOrAdd("Web");
                c.enabled = true;
                c.kind = BuildKind.Release;
                c.outputFolder = Path.Combine(dir, "Out");
                prefs.Save(project);

                var loaded = UserPrefs.Load(project);
                Assert.IsTrue(loaded.initialized);
                Assert.AreEqual(BuildKind.Release, loaded.Get("Web").kind);
                Assert.AreEqual(c.outputFolder, loaded.Get("Web").outputFolder);
                Assert.IsFalse(File.Exists(Path.Combine(project, "anything")));
            }
            finally
            {
                UserPrefs.FolderOverride = null;
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
