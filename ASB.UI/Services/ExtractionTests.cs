using System.Collections.Generic;
using ARKBreedingStats.testCases;
using ASB.Application;

namespace ASB.UI.Services
{
    public sealed class ExtractionTestItem
    {
        public required ExtractionTestCase Case { get; init; }

        /// <summary>
        /// Null if it wasn't started yet.
        /// </summary>
        public ExtractionTestResult Result { get; set; }
    }

    /// <summary>
    /// Opened tests. They are kept while other pages are displayed.
    /// </summary>
    public sealed class ExtractionTests
    {
        public List<ExtractionTestItem> Items { get; } = new();
        public string Path { get; set; }
        public bool HasChanges { get; set; }
    }
}
