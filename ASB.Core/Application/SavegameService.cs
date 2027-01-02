using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using ARKBreedingStats;

namespace ASB.Application
{
    /// <summary>
    /// Imports all tamed creatures of a savegame of ARK: Survival Evolved.
    /// </summary>
    public sealed class SavegameService
    {
        private readonly LibraryService _library;

        public SavegameService(LibraryService library) => _library = library;

        /// <param name="serverName">Null: the name of the file is used.</param>
        /// <returns>Number of new creatures.</returns>
        /// <exception cref="InvalidDataException">The file is not a savegame that can be read.</exception>
        public async Task<int> ImportAsync(string path, string serverName = null)
        {
            var before = _library.Current.creatures.Select(c => c.guid).ToHashSet();
            var uncompressed = path;
            try
            {
                if (Path.GetExtension(path).Equals(".gz", StringComparison.OrdinalIgnoreCase))
                {
                    uncompressed = Path.GetTempFileName();
                    await using var source = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
                    await using var target = File.Create(uncompressed);
                    await source.CopyToAsync(target);
                }

                await ImportSavegame.ImportCollectionFromSavegame(_library.Current, uncompressed, serverName ?? Path.GetFileNameWithoutExtension(path));
                ParentLinker.LinkAll(_library.Current);
                _library.Update(_ => { });
                return _library.Current.creatures.Count(c => !before.Contains(c.guid) && !c.flags.HasFlag(ARKBreedingStats.Library.CreatureFlags.Placeholder));
            }
            catch (Exception ex) when (ex is not InvalidDataException)
            {
                // the library that reads the file throws many different exceptions if the content is not expected
                throw new InvalidDataException(ex.Message, ex);
            }
            finally
            {
                if (uncompressed != path) File.Delete(uncompressed);
            }
        }
    }
}
