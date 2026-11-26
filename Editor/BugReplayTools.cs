using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace RubensGames.BugReporting.Editor
{
    /// <summary>
    /// Downloading reports into the project (Library/RubensBugReports) and swapping the local save files
    /// for the ones from a report — with a backup of the developer's own saves that can be restored.
    /// </summary>
    [InitializeOnLoad]
    public static class BugReplayTools
    {
        const string AutoRestorePref = "RubensBugReporter.autoRestore";

        public static string ProjectFolder => Path.GetDirectoryName(Application.dataPath);
        public static string RootFolder => Path.Combine(ProjectFolder, BugReplay.LibraryFolder);
        public static string BackupFolder => Path.Combine(RootFolder, "_my-saves-backup");
        public static string StatePath => BugReplay.StatePath(ProjectFolder);

        /// <summary>True when the local saves are currently replaced by saves from a report.</summary>
        public static bool SavesSwapped => Directory.Exists(BackupFolder);

        /// <summary>Restore own saves automatically when leaving play mode.</summary>
        public static bool AutoRestore
        {
            get => EditorPrefs.GetBool(AutoRestorePref, false);
            set => EditorPrefs.SetBool(AutoRestorePref, value);
        }

        static BugReplayTools()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change != PlayModeStateChange.EnteredEditMode || !AutoRestore || !SavesSwapped) return;
                var settings = BugReporterSettings.Instance;
                if (settings == null) return;
                try
                {
                    RestoreSaves(settings);
                    Debug.Log("[BugReporter] Przywrócono Twoje save'y po wyjściu z Play Mode.");
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            };
        }

        /// <summary>Task id of the report whose saves are installed ("" when none).</summary>
        public static string ActiveTask()
        {
            try
            {
                if (!File.Exists(StatePath)) return "";
                return MiniJson.Str(MiniJson.Deserialize(File.ReadAllText(StatePath)), "task");
            }
            catch (Exception)
            {
                return "";
            }
        }

        public static string ReportFolder(string board, string taskId)
        {
            return Path.Combine(RootFolder, Safe(board), Safe(taskId));
        }

        static string Safe(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }

        // ------------------------------------------------------------ download

        /// <summary>
        /// Downloads every file of a report (skipping the ones already on disk) and unpacks the zips
        /// into sub folders (saves/, crashes/). Returns the folder, or null when a download failed.
        /// </summary>
        public static async Task<string> DownloadAsync(string server, string board, string taskId, Dictionary<string, object> report,
            Action<string> status = null)
        {
            string rid = MiniJson.Str(report, "id");
            string folder = ReportFolder(board, taskId);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "report.json"), MiniJson.Serialize(report));

            var files = MiniJson.Arr(report, "files") ?? new List<object>();
            foreach (var f in files)
            {
                string name = Path.GetFileName(MiniJson.Str(f, "name"));
                if (name.Length == 0) continue;
                string dest = Path.Combine(folder, name);
                long size = MiniJson.Num(f, "size", -1);
                if (File.Exists(dest) && new FileInfo(dest).Length == size) continue;
                status?.Invoke("Pobieram " + name + "…");
                byte[] data = await BugReporterServer.Download(server, board, rid, name);
                if (data == null)
                {
                    status?.Invoke("Nie udało się pobrać " + name);
                    return null;
                }
                File.WriteAllBytes(dest, data);
            }

            foreach (string zipName in new[] { "saves", "crashes" })
            {
                string zip = Path.Combine(folder, zipName + ".zip");
                if (!File.Exists(zip)) continue;
                string target = Path.Combine(folder, zipName);
                if (Directory.Exists(target)) Directory.Delete(target, true);
                ExtractZip(zip, (entry) => Path.Combine(target, entry));
            }
            status?.Invoke("Pobrano do " + folder);
            return folder;
        }

        /// <summary>Unpacks a zip; mapEntry returns the destination of an entry or null to skip it. Paths escaping their folder are refused.</summary>
        static int ExtractZip(string zipFile, Func<string, string> mapEntry)
        {
            int count = 0;
            using (var zip = ZipFile.OpenRead(zipFile))
            {
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    if (name.EndsWith("/", StringComparison.Ordinal) || name.Contains("../") || Path.IsPathRooted(name)) continue;
                    string dest = mapEntry(name);
                    if (dest == null) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var src = entry.Open())
                    using (var dst = File.Create(dest))
                    {
                        src.CopyTo(dst);
                    }
                    count++;
                }
            }
            return count;
        }

        // ------------------------------------------------------------ saves: install / restore

        /// <summary>
        /// Puts the saves from a downloaded report in place of the local ones. On the first swap the local saves
        /// are moved to a backup (kept until RestoreSaves). Returns the number of installed files.
        /// </summary>
        public static int InstallSaves(BugReporterSettings settings, string reportFolder, string board, string taskId, Dictionary<string, object> report)
        {
            string zip = Path.Combine(reportFolder, "saves.zip");
            if (!File.Exists(zip)) throw new FileNotFoundException("To zgłoszenie nie ma pliku saves.zip.");
            string persistent = Application.persistentDataPath;

            var local = BugReportSaves.Enumerate(settings, persistent);
            if (!SavesSwapped)
            {
                // first swap: the files on disk are the developer's own saves — copy them aside before touching anything
                Directory.CreateDirectory(BackupFolder);
                foreach (var f in local)
                {
                    string dest = Path.Combine(BackupFolder, f.EntryName);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Copy(f.fullPath, dest, true);
                }
                foreach (var f in local)
                {
                    if (!File.Exists(Path.Combine(BackupFolder, f.EntryName)))
                        throw new IOException("Kopia zapasowa save'ów jest niepełna — nic nie zostało podmienione.");
                }
            }
            foreach (var f in local) File.Delete(f.fullPath);

            var roots = ResolveRoots(settings, persistent);
            int installed = ExtractZip(zip, entry => MapSaveEntry(entry, roots));

            string raw = MiniJson.Str(MiniJson.Obj(report, "saves"), "current");
            string current = MapSaveEntry(raw.Replace('\\', '/'), roots) ?? raw;
            Directory.CreateDirectory(RootFolder);
            File.WriteAllText(StatePath, MiniJson.Serialize(new Dictionary<string, object>
            {
                ["task"] = taskId, ["board"] = board, ["folder"] = reportFolder, ["currentSave"] = current, ["currentSaveRaw"] = raw,
            }));
            return installed;
        }

        /// <summary>Removes the report's saves and puts the developer's own saves back.</summary>
        public static void RestoreSaves(BugReporterSettings settings)
        {
            if (File.Exists(StatePath)) File.Delete(StatePath);
            if (!SavesSwapped) return;
            string persistent = Application.persistentDataPath;
            foreach (var f in BugReportSaves.Enumerate(settings, persistent)) File.Delete(f.fullPath);

            var roots = ResolveRoots(settings, persistent);
            string backup = BackupFolder;
            bool complete = true;
            foreach (string file in Directory.GetFiles(backup, "*", SearchOption.AllDirectories))
            {
                string entry = file.Substring(backup.Length).TrimStart('\\', '/').Replace('\\', '/');
                string dest = MapSaveEntry(entry, roots);
                if (dest == null)
                {
                    // the save roots in the settings changed since the backup was made — keep the file where it is
                    Debug.LogWarning("[BugReporter] Nie wiem, dokąd przywrócić " + entry + " — plik został w " + backup);
                    complete = false;
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(file, dest, true);
                File.Delete(file);
            }
            if (complete) Directory.Delete(backup, true);
            else Directory.Move(backup, backup + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        }

        static List<string> ResolveRoots(BugReporterSettings settings, string persistent)
        {
            var roots = new List<string>();
            foreach (var r in settings.saveRoots) roots.Add(BugReportSaves.ResolveRoot(r, persistent));
            return roots;
        }

        // "root<index>/<relative path>" -> full path on this machine (null for anything else, or a path leaving the root)
        static string MapSaveEntry(string entry, List<string> roots)
        {
            if (string.IsNullOrEmpty(entry) || !entry.StartsWith("root", StringComparison.Ordinal)) return null;
            int slash = entry.IndexOf('/');
            if (slash < 5 || !int.TryParse(entry.Substring(4, slash - 4), out int index)) return null;
            if (index < 0 || index >= roots.Count || roots[index] == null) return null;
            string root = Path.GetFullPath(roots[index]);
            string full = Path.GetFullPath(Path.Combine(root, entry.Substring(slash + 1)));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
    }
}
