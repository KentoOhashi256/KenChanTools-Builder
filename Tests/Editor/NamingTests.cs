using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;

namespace KenChanTools.Builder.Tests
{
    public class NamingTests
    {
        [Test]
        public void BaseName_HasAllParts()
        {
            var name = ArtifactNamer.BaseName("SampleGame", "1.2.0", "Android", BuildKind.Development, "a1b2c3d4e5f6", false);
            Assert.AreEqual("SampleGame_Ver1.2.0_Android_dev_a1b2c3d", name);
        }

        [Test]
        public void BaseName_ReleaseAndDirty()
        {
            var name = ArtifactNamer.BaseName("SampleGame", "2", "Web", BuildKind.Release, "ABCDEF0123", true);
            Assert.AreEqual("SampleGame_Ver2_Web_rel_abcdef0-dirty", name);
        }

        [Test]
        public void BaseName_NoGit_HasNoDirtyMark()
        {
            var name = ArtifactNamer.BaseName("SampleGame", "1.0", "iOS", BuildKind.Development, null, true);
            Assert.AreEqual("SampleGame_Ver1.0_iOS_dev_nogit", name);
        }

        [Test]
        public void Clean_ReplacesSeparatorsAndInvalidChars()
        {
            Assert.AreEqual("Sample-Game", ArtifactNamer.Clean("Sample_Game", "x"));
            Assert.AreEqual("My-Game-2", ArtifactNamer.Clean("My Game: 2", "x"));
            Assert.AreEqual("見本のゲーム", ArtifactNamer.Clean("見本のゲーム", "x"));
            Assert.AreEqual("x", ArtifactNamer.Clean("  ", "x"));
            Assert.AreEqual("x", ArtifactNamer.Clean("///", "x"));
        }

        [Test]
        public void ShortCommit_RejectsNonHex()
        {
            Assert.AreEqual("nogit", ArtifactNamer.ShortCommit("not-a-hash"));
            Assert.AreEqual("abc1234", ArtifactNamer.ShortCommit("abc1234"));
        }

        [Test]
        public void Unique_AddsNumberInsteadOfOverwriting()
        {
            var existing = new HashSet<string> { "A_Ver1_Web_dev_nogit", "A_Ver1_Web_dev_nogit_2" };
            Assert.AreEqual("A_Ver1_Web_dev_nogit_3", ArtifactNamer.Unique("A_Ver1_Web_dev_nogit", "", existing.Contains));
            Assert.AreEqual("B.apk", ArtifactNamer.Unique("B", ".apk", existing.Contains));
        }

        [Test]
        public void KindCheck_DetectsMismatch()
        {
            Assert.IsNull(KindCheck.Mismatch(BuildKind.Development, BuildOptions.Development | BuildOptions.CompressWithLz4));
            Assert.IsNull(KindCheck.Mismatch(BuildKind.Release, BuildOptions.None));
            Assert.IsNotNull(KindCheck.Mismatch(BuildKind.Release, BuildOptions.Development));
            Assert.IsNotNull(KindCheck.Mismatch(BuildKind.Development, BuildOptions.None));
        }

        [Test]
        public void GitInfo_ParsesCommandOutput()
        {
            Assert.IsFalse(GitInfo.ParseDirty(""));
            Assert.IsFalse(GitInfo.ParseDirty("\n"));
            Assert.IsTrue(GitInfo.ParseDirty(" M Assets/A.cs\n?? Assets/B.cs\n"));
            Assert.IsTrue(GitInfo.ParseUnpushed(null));
            Assert.IsTrue(GitInfo.ParseUnpushed("2\n"));
            Assert.IsFalse(GitInfo.ParseUnpushed("0\n"));
        }
    }
}
