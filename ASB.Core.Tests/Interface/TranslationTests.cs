using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ASB.UI.Localization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ASB.Core.Tests.Interface
{
    /// <summary>
    /// The Portuguese texts in the source are the keys of the translations, so a changed text needs a changed translation.
    /// </summary>
    [TestClass]
    public partial class TranslationTests
    {
        private const string Text = @"""((?:[^""\\]|\\.)*)""";

        [GeneratedRegex(@"(?:\bL|\b_?texts)\[\s*" + Text)]
        private static partial Regex SingleText();

        [GeneratedRegex(@"\.Count\([^""]*?,\s*" + Text + @",\s*" + Text)]
        private static partial Regex TextsWithNumber();

        [GeneratedRegex(@"\{[^}]*\}")]
        private static partial Regex Placeholder();

        [TestMethod]
        public void EveryTextIsTranslated()
        {
            var texts = Texts.Load(Texts.English);
            var used = UsedTexts();

            Assert.IsTrue(used.Count > 500, "the texts were not found");
            Assert.AreEqual(string.Empty, string.Join("\n", used.Where(t => !texts.ContainsKey(t))), "missing translations");
            Assert.AreEqual(string.Empty, string.Join("\n", texts.Keys.Where(t => !used.Contains(t))), "unused translations");
        }

        [TestMethod]
        public void TranslationsHaveTheSameValues()
        {
            foreach (var (key, translation) in Texts.Load(Texts.English))
                CollectionAssert.AreEquivalent(Values(key), Values(translation), key);

            static string[] Values(string text) => Placeholder().Matches(text).Select(m => m.Value).ToArray();
        }

        private static HashSet<string> UsedTexts([CallerFilePath] string path = null)
        {
            var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", ".."));
            var used = new HashSet<string>();
            foreach (var file in new[] { "ASB.UI", "ASB.Desktop" }.SelectMany(p => Directory.EnumerateFiles(Path.Combine(root, p), "*.*", SearchOption.AllDirectories))
                         .Where(f => f.EndsWith(".razor") || f.EndsWith(".cs")).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
            {
                var source = File.ReadAllText(file);
                foreach (Match m in SingleText().Matches(source)) used.Add(Regex.Unescape(m.Groups[1].Value));
                foreach (Match m in TextsWithNumber().Matches(source)) used.UnionWith(new[] { Regex.Unescape(m.Groups[1].Value), Regex.Unescape(m.Groups[2].Value) });
            }
            return used;
        }
    }
}
