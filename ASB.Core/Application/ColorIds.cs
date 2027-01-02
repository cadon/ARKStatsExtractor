using System;
using System.Collections.Generic;

namespace ASB.Application
{
    /// <summary>
    /// Reads color ids the user entered, e.g. "2, 14-22".
    /// </summary>
    public static class ColorIds
    {
        /// <summary>
        /// Parts that are not a number or range are ignored.
        /// </summary>
        public static HashSet<byte> Parse(string text)
        {
            var ids = new HashSet<byte>();
            foreach (var part in (text ?? string.Empty).Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var ends = part.Split('-');
                if (!byte.TryParse(ends[0], out var from)) continue;
                var to = from;
                if (ends.Length > 1 && !byte.TryParse(ends[1], out to)) continue;
                for (int id = Math.Min(from, to); id <= Math.Max(from, to); id++) ids.Add((byte)id);
            }
            return ids;
        }
    }
}
