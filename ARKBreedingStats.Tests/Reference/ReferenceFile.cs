using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ARKBreedingStats.Tests.Reference
{
    /// <summary>
    /// Compares calculated results line by line with the results recorded from the original application.
    /// Set the environment variable ASB_UPDATE_REFERENCE to 1 to record the current results instead.
    /// </summary>
    internal static class ReferenceFile
    {
        private const string UpdateVariable = "ASB_UPDATE_REFERENCE";

        public static bool Updating => Environment.GetEnvironmentVariable(UpdateVariable) == "1";

        public static string PathOf(string fileName, [CallerFilePath] string sourceFile = null)
        {
            // when recording, write to the source folder, else use the copy next to the test assembly
            var folder = Updating ? Path.GetDirectoryName(sourceFile) : Path.Combine(AppContext.BaseDirectory, "Reference");
            return Path.Combine(folder, "Data", fileName);
        }

        public static void Verify(string fileName, IReadOnlyList<string> actual)
        {
            Assert.IsTrue(actual.Count > 0, "No results were calculated.");
            var path = PathOf(fileName);
            if (Updating)
            {
                File.WriteAllText(path, string.Join("\n", actual) + "\n", new UTF8Encoding(false));
                Assert.Inconclusive($"Reference {fileName} recorded with {actual.Count} lines. Review the changes and run the tests again without {UpdateVariable}.");
            }

            var expected = File.ReadAllLines(path);
            var differences = Enumerable.Range(0, Math.Max(expected.Length, actual.Count))
                .Where(i => i >= expected.Length || i >= actual.Count || expected[i] != actual[i])
                .ToArray();
            if (differences.Length == 0) return;

            var message = new StringBuilder($"{differences.Length} of {expected.Length} lines differ from {fileName}.");
            foreach (var i in differences.Take(3))
                message.Append($"\nline {i + 1}\n  expected: {(i < expected.Length ? expected[i] : "(none)")}\n  actual:   {(i < actual.Count ? actual[i] : "(none)")}");
            Assert.Fail(message.ToString());
        }
    }
}
