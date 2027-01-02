using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using ARKBreedingStats;
using ARKBreedingStats.ocr;
using ASB.Application;

namespace ASB.Infrastructure
{
    /// <summary>
    /// Where the texts are on the screen and how their characters look like, for each resolution of the game.
    /// </summary>
    public sealed class ScreenTemplates
    {
        private readonly string _folder;
        private readonly Dictionary<(int width, int height), OcrTemplate> _loaded = new();

        public ScreenTemplates(PreferencesStore preferences) : this(Path.Combine(preferences.Folder, "ocr")) { }

        internal ScreenTemplates(string folder) => _folder = folder;

        /// <returns>Null if there is no template for the resolution.</returns>
        public OcrTemplate Find(int width, int height)
        {
            if (_loaded.TryGetValue((width, height), out var template)) return template;
            // changed templates of the user are preferred
            template = Files.Select(Load).FirstOrDefault(t => t?.resolutionWidth == width && t.resolutionHeight == height);
            if (template != null) _loaded[(width, height)] = template;
            return template;
        }

        public IReadOnlyList<(int width, int height)> Resolutions => Files.Select(Load).Where(t => t != null).Select(t => (t.resolutionWidth, t.resolutionHeight)).Distinct().Order().ToArray();

        public bool IsChanged(OcrTemplate template) => File.Exists(PathOf(template));

        /// <summary>
        /// Creates a template from the one with the most similar height. The positions must be checked by the user.
        /// </summary>
        public OcrTemplate Create(int width, int height)
        {
            var source = Files.Select(Load).Where(t => t != null).MinBy(t => Math.Abs(t.resolutionHeight - height));
            if (source == null) return null;
            // the size of the interface depends on the height, it's in the center of the screen
            var scale = height / (double)source.resolutionHeight;
            Rectangle Move(Rectangle r) => r.IsEmpty ? r : new Rectangle((int)Math.Round(width / 2d + (r.X - source.resolutionWidth / 2d) * scale), (int)Math.Round(r.Y * scale), (int)Math.Round(r.Width * scale), (int)Math.Round(r.Height * scale));
            (source.resolutionWidth, source.resolutionHeight, source.UsedLabelRectangles) = (width, height, source.UsedLabelRectangles.Select(Move).ToArray());
            source.LabelRectangles = new Dictionary<string, Rectangle[]> { [OcrTemplate.DefaultLabelsName] = source.UsedLabelRectangles };
            source.SelectedLabelSetName = OcrTemplate.DefaultLabelsName;
            source.RecognitionPatterns.TrainingSettings.IsTrainingEnabled = true;
            _loaded[(width, height)] = source;
            Save(source);
            return source;
        }

        /// <summary>
        /// Uses a template file of the original application.
        /// </summary>
        /// <returns>Null if the file is not a template.</returns>
        public OcrTemplate Import(string path)
        {
            var template = Load(path);
            if (template == null || template.resolutionWidth <= 0 || template.resolutionHeight <= 0 || template.RecognitionPatterns.Texts.Count == 0) return null;
            _loaded[(template.resolutionWidth, template.resolutionHeight)] = template;
            Save(template);
            return template;
        }

        public bool Save(OcrTemplate template)
        {
            try
            {
                Directory.CreateDirectory(_folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
            return FileService.SaveJsonFile(PathOf(template), template, out _, new Newtonsoft.Json.Converters.VersionConverter());
        }

        /// <summary>
        /// Uses the template of the application again.
        /// </summary>
        public void Reset(OcrTemplate template)
        {
            _loaded.Remove((template.resolutionWidth, template.resolutionHeight));
            FileService.TryDeleteFile(PathOf(template));
        }

        private IEnumerable<string> Files => new[] { _folder, FileService.GetJsonPath(FileService.OcrFolderName) }.Where(Directory.Exists).SelectMany(f => Directory.EnumerateFiles(f, "*.json"));

        private string PathOf(OcrTemplate template) => Path.Combine(_folder, $"ocr_{template.resolutionWidth}x{template.resolutionHeight}.json");

        private static OcrTemplate Load(string path)
        {
            if (!FileService.LoadJsonFile(path, out OcrTemplate template, out _, new Newtonsoft.Json.Converters.VersionConverter())) return null;
            template.InitializeOcrTemplate();
            return template;
        }
    }
}
