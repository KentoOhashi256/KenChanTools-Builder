using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEngine;

namespace KenChanTools.Builder
{
    /// <summary>ビルドできるデバイス1つ（画面の列1つ）。</summary>
    public sealed class Device
    {
        public string Id;
        /// <summary>画面とファイル名に出す名前（Android・Windows・Web・iOS・Build Profile の名前）。</summary>
        public string Label;
        public BuildTarget Target;
        public BuildTargetGroup Group;
        /// <summary>Build Profile の列なら、その場所（Assets/…）。</summary>
        public string ProfilePath;
        /// <summary>選べない理由。null なら選べる。</summary>
        public string Unavailable;

        public bool IsProfile => !string.IsNullOrEmpty(ProfilePath);
        public bool Usable => Unavailable == null;

        /// <summary>出来上がりが1つのファイルか（Android）。ほかはフォルダ。</summary>
        public bool ProducesFile => Target == BuildTarget.Android;
    }

    public static class DeviceCatalog
    {
        public const string AndroidId = "Android";
        public const string WindowsId = "Windows";
        public const string WebId = "Web";
        public const string IosId = "iOS";
        const string ProfilePrefix = "profile:";

        /// <summary>Android・Windows・Web・iOS と、プロジェクトの Build Profile を並べる。</summary>
        public static List<Device> List()
        {
            var list = new List<Device>
            {
                Standard(AndroidId, BuildTarget.Android, BuildTargetGroup.Android, "Android Build Support"),
                Standard(WindowsId, BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone,
                    Application.platform == RuntimePlatform.WindowsEditor ? "Windows Build Support" : "Windows Build Support (Mono)"),
                Standard(WebId, BuildTarget.WebGL, BuildTargetGroup.WebGL, "Web Build Support"),
                Standard(IosId, BuildTarget.iOS, BuildTargetGroup.iOS, "iOS Build Support"),
            };
            foreach (var guid in AssetDatabase.FindAssets("t:BuildProfile"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.StartsWith("Assets/")) continue;
                var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(path);
                if (profile == null) continue;
                var target = ProfileTarget(profile);
                var group = BuildPipeline.GetBuildTargetGroup(target);
                var d = new Device
                {
                    Id = ProfilePrefix + guid,
                    Label = Path.GetFileNameWithoutExtension(path),
                    Target = target,
                    Group = group,
                    ProfilePath = path,
                };
                d.Unavailable = ReasonUnavailable(target, group, ModuleName(target));
                list.Add(d);
            }
            return list;
        }

        static Device Standard(string id, BuildTarget target, BuildTargetGroup group, string module) => new Device
        {
            Id = id,
            Label = id,
            Target = target,
            Group = group,
            Unavailable = ReasonUnavailable(target, group, module),
        };

        static string ModuleName(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.Android: return "Android Build Support";
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64: return "Windows Build Support";
                case BuildTarget.WebGL: return "Web Build Support";
                case BuildTarget.iOS: return "iOS Build Support";
                case BuildTarget.StandaloneOSX: return "Mac Build Support";
                case BuildTarget.StandaloneLinux64: return "Linux Build Support";
                default: return target + " Build Support";
            }
        }

        static string ReasonUnavailable(BuildTarget target, BuildTargetGroup group, string module)
        {
            if (!BuildPipeline.IsBuildTargetSupported(group, target)) return module + " が未インストール";
            if (Application.platform == RuntimePlatform.OSXEditor
                && (target == BuildTarget.StandaloneWindows || target == BuildTarget.StandaloneWindows64)
                && PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone) == ScriptingImplementation.IL2CPP)
                return "Mac では Windows（IL2CPP）はビルドできない";
            return null;
        }

        /// <summary>Build Profile が対象にするデバイス。公開の API が無いので、保存された値を読む。</summary>
        internal static BuildTarget ProfileTarget(BuildProfile profile)
        {
            var so = new SerializedObject(profile);
            var p = so.FindProperty("m_BuildTarget");
            return p != null ? (BuildTarget)p.intValue : BuildTarget.NoTarget;
        }

        /// <summary>今 Unity で開いているデバイスの ID。どの列にも当たらなければ null。</summary>
        public static string CurrentId(IList<Device> devices)
        {
            var active = BuildProfile.GetActiveBuildProfile();
            if (active != null)
            {
                var path = AssetDatabase.GetAssetPath(active);
                foreach (var d in devices)
                    if (d.IsProfile && d.ProfilePath == path) return d.Id;
            }
            var t = EditorUserBuildSettings.activeBuildTarget;
            foreach (var d in devices)
                if (!d.IsProfile && (d.Target == t || (d.Id == WindowsId && t == BuildTarget.StandaloneWindows))) return d.Id;
            return null;
        }
    }
}
