using ARKBreedingStats.miscClasses;
using ARKBreedingStats.settings;
using FluentFTP;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ARKBreedingStats.utils;
using FluentFTP.Exceptions;

namespace ARKBreedingStats
{
    public partial class Form1
    {
        private async void SavegameImportClick(object sender, EventArgs e)
        {
            string error = null;
            if (sender is ToolStripMenuItem tsmi && tsmi.Tag is ATImportFileLocation atImportFileLocation)
            {
                error = await RunSavegameImport(atImportFileLocation);
            }
            else
            {
                var initialFolder = Properties.Settings.Default.ManualSaveGameImportFolder;
                if (string.IsNullOrEmpty(initialFolder) || !Directory.Exists(initialFolder))
                    initialFolder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

                string saveFileLocation = null;
                using (OpenFileDialog dlg = new OpenFileDialog
                {
                    Filter = "ARK save file (*.ark)|*.ark",
                    InitialDirectory = initialFolder
                })
                {
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        saveFileLocation = dlg.FileName;
                        Properties.Settings.Default.ManualSaveGameImportFolder = Path.GetDirectoryName(dlg.FileName);
                    }
                }

                if (string.IsNullOrEmpty(saveFileLocation)) return;

                error = await RunSavegameImport(saveFileLocation);
            }

            if (string.IsNullOrEmpty(error)) return;
            MessageBoxes.ShowMessageBox(error, "Savegame import error");
        }

        /// <summary>
        /// Imports the creatures from the given saveGame. ftp is possible.
        /// </summary>
        /// <returns>null on success, else an error message to show, or an empty string if the error was already displayed.</returns>
        private async Task<string> RunSavegameImport(ATImportFileLocation atImportFileLocation, bool silent = false)
        {
            return await RunSavegameImport(atImportFileLocation.FileLocation, atImportFileLocation.ConvenientName,
                 atImportFileLocation.ServerName, silent);
        }

        /// <summary>
        /// Imports the creatures from the given saveGame. ftp is possible.
        /// </summary>
        /// <param name="silent">If true, no message boxes are shown and the library tab is not opened, used for automatic imports.</param>
        /// <returns>null on success, else an error message to show, or an empty string if the error was already displayed.</returns>
        private async Task<string> RunSavegameImport(string fileLocation, string convenientName = null, string serverName = null, bool silent = false)
        {
            TsbQuickSaveGameImport.Enabled = false;
            TsbQuickSaveGameImport.BackColor = UiColors.Current.Caution;
            ToolStripStatusLabelImport.Text = $"{Loc.S("ImportingSavegame")} {convenientName ?? fileLocation}";
            ToolStripStatusLabelImport.Visible = true;

            string workingCopyFolderPath = Properties.Settings.Default.savegameExtractionPath;
            string workingCopyFilePath = null;
            try
            {
                // working dir not configured? use temp dir
                // luser configured savegame folder as working dir? use temp dir instead
                if (string.IsNullOrWhiteSpace(workingCopyFolderPath) ||
                    Path.GetDirectoryName(fileLocation) == workingCopyFolderPath)
                {
                    workingCopyFolderPath = Path.GetTempPath();
                }

                string uriFileRegex = null;

                var indexLastSlash = fileLocation.LastIndexOf('/');
                if (indexLastSlash > 0)
                {
                    var lastUriSegment = fileLocation.Split('/').Last();
                    if (lastUriSegment.Contains("*") || lastUriSegment.Contains("(?<"))
                    {
                        fileLocation = fileLocation.Substring(0, indexLastSlash);
                        uriFileRegex = lastUriSegment;
                    }
                }

                if (Uri.TryCreate(fileLocation, UriKind.Absolute, out var uri)
                    && uri.Scheme != "file")
                {
                    switch (uri.Scheme)
                    {
                        case "ftp":
                        case "ftps":
                            string errorMessage;
                            (workingCopyFilePath, errorMessage) = await CopyFtpFileAsync(uri, uriFileRegex, convenientName ?? serverName ?? fileLocation,
                               workingCopyFolderPath);
                            if (errorMessage != null)
                                // the user didn't enter credentials
                                return errorMessage;
                            break;
                        default:
                            throw new Exception($"Unsupported uri scheme: {uri.Scheme}");
                    }
                }
                else
                {
                    if (!File.Exists(fileLocation))
                        return $"File not found: {fileLocation}";

                    workingCopyFilePath = Path.Combine(workingCopyFolderPath,
                         Path.GetFileName(fileLocation));
                    try
                    {
                        File.Copy(fileLocation, workingCopyFilePath, true);
                    }
                    catch (Exception ex)
                    {
                        if (silent)
                            return $"Error while copying the save game file to the working directory\n{workingCopyFolderPath}\n{ex.Message}";
                        MessageBoxes.ExceptionMessageBox(ex, $"Error while copying the save game file to the working directory\n{workingCopyFolderPath}\nIt's recommended to leave the setting for the working folder empty.");
                        return string.Empty;
                    }
                }

                var fileSize = new FileInfo(workingCopyFilePath).Length;
                if (!silent && fileSize > int.MaxValue
                     && MessageBox.Show($"The file is very large (~{Math.Round(fileSize / 1e9, 1)} GB), importing can take some minutes. Continue?", "Importing large file", MessageBoxButtons.YesNo) != DialogResult.Yes)
                {
                    return "Import aborted by user because of large file size";
                }

                var changed = await ImportSavegame.ImportCollectionFromSavegame(_creatureCollection, workingCopyFilePath, serverName, silent);

                if (changed || !silent)
                    UpdateCreatureParentLinkingSort(goToLibraryTab: !silent);

                // if unknown mods are used in the savegame-file and the user wants to load the missing mod-files, do it
                if (_creatureCollection.ModValueReloadNeeded
                    && LoadModValuesOfCollection(_creatureCollection, true, true))
                    SetCollectionChanged(true);
            }
            catch (Exception ex)
            {
                if (silent)
                    return ExceptionMessages.WithInner(ex);
                MessageBoxes.ExceptionMessageBox(ex, $"An error occurred while importing the file {fileLocation}.", "Save file import error");
                return string.Empty;
            }
            finally
            {
                FileService.TryDeleteFile(workingCopyFilePath);
                TsbQuickSaveGameImport.Enabled = true;
                TsbQuickSaveGameImport.BackColor = SystemColors.Control;
                ToolStripStatusLabelImport.Visible = false;
            }

            return null; // no error
        }

        private async Task<(string filePath, string errorMessage)> CopyFtpFileAsync(Uri ftpUri, string fileRegex, string serverName, string workingCopyFolder)
        {
            var credentialsByServerName = LoadSavedCredentials();
            credentialsByServerName.TryGetValue(serverName, out var credentials);

            var dialogText = $"Ftp Credentials for {serverName}";

            using (var cancellationTokenSource = new CancellationTokenSource())
            using (var progressDialog = new FtpProgressForm(cancellationTokenSource))
            {
                while (true)
                {
                    if (credentials == null)
                    {
                        // get new credentials
                        using (var dialog = new FtpCredentialsForm { Text = dialogText })
                        {
                            if (dialog.ShowDialog(this) == DialogResult.Cancel)
                            {
                                return (null, "no credentials given, aborted by user");
                            }

                            credentials = dialog.Credentials;

                            if (dialog.SaveCredentials)
                            {
                                credentialsByServerName[serverName] = credentials;
                                Properties.Settings.Default.SavedFtpCredentials = Encryption.Protect(JsonConvert.SerializeObject(credentialsByServerName));
                                Properties.Settings.Default.Save();
                            }
                        }
                    }
                    var client = new AsyncFtpClient(ftpUri.Host, credentials.Username, credentials.Password, ftpUri.Port);
                    if (ftpUri.Scheme == "ftps")
                    {
                        client.Config.EncryptionMode = FtpEncryptionMode.Auto;
                        client.Config.ValidateAnyCertificate = true;
                    }

                    string ftpPath = null;

                    try
                    {
                        if (progressDialog.IsDisposed)
                            return (null, "aborted by user");

                        progressDialog.StatusText = $"Authenticating on server {serverName}";
                        if (!progressDialog.Visible)
                            progressDialog.Show(this);

                        // TODO
                        // cancel token doesn't work correctly, instead of throwing 
                        // TaskCanceledException
                        // on cancelling it throws
                        // Cannot access a disposed object. Object name: 'System.Net.Sockets.Socket'.
                        await client.Connect(token: cancellationTokenSource.Token);

                        progressDialog.StatusText = "Finding most recent file";
                        await Task.Yield();

                        ftpPath = ftpUri.AbsolutePath;

                        if (fileRegex != null)
                        {
                            var mostRecentlyModifiedMatch =
                                await GetLastModifiedFileAsync(client, ftpUri, fileRegex, cancellationTokenSource.Token);
                            if (mostRecentlyModifiedMatch == null)
                            {
                                throw new FileNotFoundException($"'{fileRegex}'");
                            }

                            ftpPath = mostRecentlyModifiedMatch.FullName;
                        }

                        var fileName = Path.GetFileName(ftpPath);

                        progressDialog.FileName = fileName;
                        progressDialog.StatusText = $"Downloading {fileName}";
                        await Task.Yield();

                        var filePath = Path.Combine(workingCopyFolder, Path.GetFileName(ftpPath));
                        await client.DownloadFile(filePath, ftpPath, FtpLocalExists.Overwrite, FtpVerify.Retry, progressDialog, token: cancellationTokenSource.Token);
                        await Task.Delay(500, cancellationTokenSource.Token);

                        if (filePath.EndsWith(".gz"))
                        {
                            progressDialog.StatusText = $"Decompressing {fileName}";
                            await Task.Yield();

                            filePath = await DecompressGZippedFileAsync(filePath, cancellationTokenSource.Token);
                        }

                        return (filePath, null);
                    }
                    catch (FtpAuthenticationException ex)
                    {
                        // if auth fails, clear credentials, alert the user and loop until either auth succeeds or the user cancels
                        progressDialog.StatusText = $"Authentication failed: {ex.Message}";
                        credentials = null;
                        await Task.Delay(1000);
                    }
                    catch (OperationCanceledException)
                    {
                        await client.DisposeAsync();
                        return (null, "aborted by user");
                    }
                    catch (FileNotFoundException ex)
                    {
                        await client.DisposeAsync();
                        return (null, $"File not found using regex pattern {ex.Message}");
                    }
                    catch (Exception ex)
                    {
                        var errorMessage = $"Unexpected error while determining and downloading file\n{ftpPath}\n{ExceptionMessages.WithInner(ex)}";
                        if (progressDialog.IsDisposed)
                        {
                            await client.DisposeAsync();
                            return (null, errorMessage);
                        }
                        progressDialog.StatusText = errorMessage + "\n\nTrying again in some seconds.";
                        await Task.Delay(3000);
                    }
                    finally
                    {
                        await client.DisposeAsync();
                    }
                }
            }
        }

        /// <summary>
        /// Loads the encrypted ftp credentials from settings, decrypts them, then returns them as a hostname to credentials dictionary
        /// </summary>
        private static Dictionary<string, FtpCredentials> LoadSavedCredentials()
        {
            try
            {
                var savedCredentials = Encryption.Unprotect(Properties.Settings.Default.SavedFtpCredentials);

                if (!string.IsNullOrEmpty(savedCredentials))
                {
                    var savedDictionary = JsonConvert.DeserializeObject<Dictionary<string, FtpCredentials>>(savedCredentials);

                    // Ensure that the resulting dictionary is case insensitive on hostname
                    return new Dictionary<string, FtpCredentials>(savedDictionary, StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                MessageBoxes.ExceptionMessageBox(ex, $"An error occurred while loading saved ftp credentials.");
            }

            return new Dictionary<string, FtpCredentials>(StringComparer.OrdinalIgnoreCase);
        }

        private async Task<string> DecompressGZippedFileAsync(string filePath, CancellationToken cancellationToken)
        {
            var newFileName = filePath.Remove(filePath.Length - 3);

            using (var originalFileStream = File.OpenRead(filePath))
            using (var decompressedFileStream = File.Create(newFileName))
            using (var decompressionStream = new GZipStream(originalFileStream, CompressionMode.Decompress))
            {
                await decompressionStream.CopyToAsync(decompressedFileStream, 81920, cancellationToken);
            }

            return newFileName;
        }

        public async Task<FtpListItem> GetLastModifiedFileAsync(AsyncFtpClient client, Uri ftpUri, string fileRegex, CancellationToken cancellationToken)
        {
            var folderUri = new Uri(ftpUri, ".");
            var listItems = await client.GetListing(folderUri.AbsolutePath, cancellationToken);

            Regex fileNameRegex;
            if (!fileRegex.Contains("(?<"))
            {
                // assume only simple wildcard
                //  Turn the wildcard into a regex pattern   "super*.foo" ->  "^super.*?\.foo$"
                fileNameRegex = new Regex("^" + Regex.Escape(fileRegex).Replace(@"\*", ".*?") + "$");

                return listItems
                    .OrderByDescending(x => x.Modified)
                    .FirstOrDefault(x => fileNameRegex.IsMatch(x.Name));
            }

            fileNameRegex = new Regex(fileRegex);

            // order by named groups descending
            var listWithMatches = listItems.Select(f => (ftpFile: f, match: fileNameRegex.Match(f.Name))).Where(f => f.Item2.Success).ToArray();

            switch (listWithMatches.Length)
            {
                case 0: return null;
                case 1: return listWithMatches[0].ftpFile;
            }

            var regexGroupNames = fileNameRegex.GetGroupNames().Where(n => n != "0").OrderBy(n => n).ToArray();
            if (regexGroupNames.Length == 0)
                return listWithMatches.First().ftpFile;

            var orderedListWithMatches =
                listWithMatches.OrderByDescending(f => f.match.Groups[regexGroupNames[0]].Value);

            for (int g = 1; g < regexGroupNames.Length; g++)
            {
                var groupName = regexGroupNames[g]; // closure
                orderedListWithMatches =
                    orderedListWithMatches.ThenByDescending(f => f.match.Groups[groupName].Value);
            }

            var orderedList = orderedListWithMatches.ToArray();

            return orderedList.First().ftpFile;
        }

        /// <summary>
        /// Quick import of selected save games.
        /// </summary>
        private async void TsbQuickSaveGameImport_Click(object sender, EventArgs e)
        {
            var saveImports = Properties.Settings.Default.arkSavegamePaths;
            if (saveImports?.Any() != true)
            {
                if (MessageBox.Show(
                    "No save game files are configured for importing.\nYou can do this in the settings. Do you want to open the according settings-page?",
                    $"Save import not configured - {Utils.ApplicationNameVersion}", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    OpenSettingsDialog(Settings.SettingsTabPages.SaveImport);
                return;
            }

            var importLocations = Properties.Settings.Default.arkSavegamePaths
                .Select(ATImportFileLocation.CreateFromString).Where(i => i.ImportWithQuickImport).ToArray();

            if (!importLocations.Any())
            {
                if (MessageBox.Show(
                    "No save game files for the quick import are selected.\nYou can do this in the settings. Do you want to open the according settings-page?",
                    $"Quick import not configured - {Utils.ApplicationNameVersion}", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    OpenSettingsDialog(Settings.SettingsTabPages.SaveImport);
                return;
            }

            var results = new List<string>();

            foreach (var importFile in importLocations)
            {
                if (string.IsNullOrEmpty(importFile.FileLocation)
                    || (!(Uri.TryCreate(importFile.FileLocation, UriKind.Absolute, out var uri) && uri.Scheme == "ftp")
                        && !File.Exists(importFile.FileLocation)
                    ))
                {
                    results.Add($"{importFile.ConvenientName}: Error: the file does not exist:\n{importFile.FileLocation}");
                    continue;
                }

                var error = await RunSavegameImport(importFile);

                results.Add(error == null
                        ? $"{importFile.ConvenientName}: Successfully imported."
                        : $"{importFile.ConvenientName}: Error during import:" + (string.IsNullOrEmpty(error) ? string.Empty : $"\n{error}")
                    );
            }

            SetMessageLabelText("Save game import done\r\n" + string.Join("\r\n--------\r\n", results), MessageBoxIcon.Information);
            if (listViewLibrary.SelectedIndices.Count > 0)
                _ignoreNextMessageLabel = true;
            //MessageBoxes.ShowMessageBox(string.Join("\n\n--------\n\n", results), "Save game import done", MessageBoxIcon.Information);
        }

        #region automatic savegame import

        private const int SavegameAutoImportIntervalMs = 15000;
        private System.Windows.Forms.Timer _savegameAutoImportTimer;
        private readonly SavegameAutoImportTracker _savegameAutoImportTracker = new SavegameAutoImportTracker(TimeSpan.FromSeconds(3));
        private bool _savegameAutoImportRunning;

        /// <summary>
        /// Starts the timer which checks configured savegame locations for changes and imports them automatically.
        /// </summary>
        private void InitializeSavegameAutoImport()
        {
            if (_savegameAutoImportTimer != null) return;
            _savegameAutoImportTimer = new System.Windows.Forms.Timer { Interval = SavegameAutoImportIntervalMs };
            _savegameAutoImportTimer.Tick += SavegameAutoImportTimer_Tick;
            _savegameAutoImportTimer.Start();
        }

        private async void SavegameAutoImportTimer_Tick(object sender, EventArgs e)
        {
            if (_savegameAutoImportRunning || _creatureCollection == null) return;

            var locationsToImport = _savegameAutoImportTracker.GetLocationsToImport(
                (Properties.Settings.Default.arkSavegamePaths ?? Array.Empty<string>()).Select(ATImportFileLocation.CreateFromString),
                DateTime.UtcNow);
            if (!locationsToImport.Any()) return;

            _savegameAutoImportRunning = true;
            try
            {
                foreach (var location in locationsToImport)
                {
                    var error = await RunSavegameImport(location, true);
                    if (!string.IsNullOrEmpty(error))
                    {
                        // no message boxes in the automatic import, show errors in the status bar
                        ToolStripStatusLabelImport.Text = $"Auto-import of {location.ConvenientName} failed: {error}";
                        ToolStripStatusLabelImport.Visible = true;
                    }
                }
            }
            finally
            {
                _savegameAutoImportRunning = false;
            }
        }

        #endregion
    }
}
