using UnityEditor;

namespace KenChanTools.Builder
{
    /// <summary>
    /// 開発用・配布用の取り違えを止める。ビルドの記録（BuildReport）に残った設定が、画面で選んだ種類と違えば失敗にする。
    /// </summary>
    public static class KindCheck
    {
        public static BuildKind FromOptions(BuildOptions options) =>
            (options & BuildOptions.Development) != 0 ? BuildKind.Development : BuildKind.Release;

        /// <summary>違っていれば理由の1行。合っていれば null。</summary>
        public static string Mismatch(BuildKind chosen, BuildOptions reported)
        {
            var actual = FromOptions(reported);
            if (actual == chosen) return null;
            return $"選んだ種類は {Label(chosen)} なのに、{Label(actual)} でビルドされた";
        }

        public static string Label(BuildKind kind) => kind == BuildKind.Development ? "Development" : "Release";
    }
}
