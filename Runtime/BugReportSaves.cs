using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace RubensGames.BugReporting
{
    /// <summary>One save file found in a save root.</summary>
    public struct BugSaveFile
    {
        public int rootIndex;
        public string fullPath;
        /// <summary>Path relative to its root, with / separators.</summary>
        public string relativePath;
        public long size;
        public DateTime modifiedUtc;

        /// <summary>Name inside saves.zip: root&lt;index&gt;/&lt;relative path&gt;.</summary>
        public string EntryName => "root" + rootIndex + "/" + relativePath;
    }

    /// <summary>
    /// Finds the game's save files according to the settings. Used by the game (to send them)
    /// and by the editor (to swap local saves for the ones from a report). Safe to call from any thread.
    /// </summary>
    public static class BugReportSaves
    {
        /// <summary>Folder of a save root on this machine, or null when it cannot be resolved.</summary>
        public static string ResolveRoot(BugSaveRoot root, string persistentDataPath)
        {
            if (root == null) return null;
            string sub = (root.path ?? "").Trim();
            try
            {
                if (root.kind == BugSaveRootKind.AbsolutePath)
                {
                    if (sub.Length == 0) return null;
                    return Path.GetFullPath(Environment.ExpandEnvironmentVariables(sub));
                }
                return Path.GetFullPath(sub.Length == 0 ? persistentDataPath : Path.Combine(persistentDataPath, sub));
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static List<BugSaveFile> Enumerate(BugReporterSettings settings, string persistentDataPath)
        {
            var result = new List<BugSaveFile>();
            if (settings == null || settings.saveRoots == null) return result;
            var excludes = BuildExcludes(settings.saveExcludes);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < settings.saveRoots.Count; i++)
            {
                var root = settings.saveRoots[i];
                string dir = ResolveRoot(root, persistentDataPath);
                if (dir == null || !Directory.Exists(dir)) continue;
                string pattern = string.IsNullOrEmpty(root.searchPattern) ? "*" : root.searchPattern;
                IEnumerable<string> files;
                try
                {
                    files = Directory.GetFiles(dir, pattern, root.recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly);
                }
                catch (Exception)
                {
                    continue;
                }
                foreach (string file in files)
                {
                    string rel = Relative(dir, file);
                    if (rel == null || IsExcluded(rel, excludes) || !seen.Add(file)) continue;
                    try
                    {
                        var info = new FileInfo(file);
                        result.Add(new BugSaveFile
                        {
                            rootIndex = i, fullPath = file, relativePath = rel, size = info.Length, modifiedUtc = info.LastWriteTimeUtc,
                        });
                    }
                    catch (Exception)
                    {
                        // file vanished or is not readable — skip it
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// Turns what the game reported as its current save (full path, relative path or just a name)
        /// into the entry name used in saves.zip when it points at one of the found files; otherwise returns it unchanged.
        /// </summary>
        public static string DescribeCurrent(string current, List<BugSaveFile> files)
        {
            if (string.IsNullOrEmpty(current) || files == null) return current ?? "";
            string norm = current.Replace('\\', '/');
            foreach (var f in files)
            {
                if (string.Equals(f.fullPath.Replace('\\', '/'), norm, StringComparison.OrdinalIgnoreCase)) return f.EntryName;
            }
            foreach (var f in files)
            {
                if (string.Equals(f.relativePath, norm, StringComparison.OrdinalIgnoreCase)) return f.EntryName;
            }
            return current;
        }

        static string Relative(string root, string file)
        {
            string r = root.Replace('\\', '/').TrimEnd('/') + "/";
            string f = file.Replace('\\', '/');
            return f.StartsWith(r, StringComparison.OrdinalIgnoreCase) ? f.Substring(r.Length) : null;
        }

        struct Exclude
        {
            public Regex regex;
            public bool nameOnly;
        }

        static List<Exclude> BuildExcludes(List<string> patterns)
        {
            var list = new List<Exclude>();
            if (patterns == null) return list;
            foreach (string raw in patterns)
            {
                string p = (raw ?? "").Trim().Replace('\\', '/');
                if (p.Length == 0) continue;
                string rx = "^" + Regex.Escape(p).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                list.Add(new Exclude { regex = new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), nameOnly = p.IndexOf('/') < 0 });
            }
            return list;
        }

        static bool IsExcluded(string relativePath, List<Exclude> excludes)
        {
            int slash = relativePath.LastIndexOf('/');
            string name = slash < 0 ? relativePath : relativePath.Substring(slash + 1);
            foreach (var e in excludes)
            {
                if (e.regex.IsMatch(relativePath)) return true;
                if (e.nameOnly && e.regex.IsMatch(name)) return true;
            }
            return false;
        }
    }
}
