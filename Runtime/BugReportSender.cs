using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace RubensGames.BugReporting
{
    /// <summary>Progress of a report being sent; read it every frame from the window.</summary>
    public sealed class BugReportProgress
    {
        /// <summary>"preparing" while files are collected, "sending" during the upload.</summary>
        public volatile string Stage = "preparing";
        internal Func<float> probe;
        /// <summary>Upload progress 0..1.</summary>
        public float Upload => probe != null ? Mathf.Clamp01(probe()) : 0f;
    }

    /// <summary>
    /// Collects the data (system, logs, saves, crashes), packs it and sends it to the server.
    /// Call from the main thread; file work runs on a background thread.
    /// </summary>
    public static class BugReportSender
    {
        const int MaxBody = 46 * 1024 * 1024;          // the server accepts 48 MB
        const long MaxCrashBytes = 24L * 1024 * 1024;
        const long MaxCrashFile = 16L * 1024 * 1024;
        static readonly string[] AllowedExt = { "jpg", "png", "txt", "log", "json", "zip", "dmp" };
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("RGBR1\n");

        // Values that may only be read on the main thread.
        sealed class Context
        {
            public string persistentDataPath;
            public string logPath;
            public string crashDir;
        }

        public static async Task<BugReportResult> SendAsync(BugReportDraft draft, BugReporterSettings settings, BugReportProgress progress = null)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            progress = progress ?? new BugReportProgress();
            var texts = settings != null ? settings.texts : new BugReportTexts();
            if (settings == null || !settings.IsConfigured) return Fail(texts.Get("errorNotConfigured"), 0);

            var ctx = new Context
            {
                persistentDataPath = Application.persistentDataPath,
                logPath = Application.consoleLogPath,
                crashDir = CrashDirectory(),
            };
            Dictionary<string, object> report = BuildReport(draft, settings);

            byte[] body;
            try
            {
                body = await Task.Run(() => Package(draft, settings, ctx, report));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return Fail(e.Message, 0);
            }
            if (body.Length > MaxBody) return Fail(texts.Get("errorTooLarge"), 413);

            progress.Stage = "sending";
            string url = settings.ServerUrl + "/bugs/api.php?action=submit&board=" + UnityWebRequest.EscapeURL(settings.boardId);
            using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                req.uploadHandler = new UploadHandlerRaw(body) { contentType = "application/octet-stream" };
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("X-Bug-Key", settings.submitKey);
                req.timeout = 600;
                var done = new TaskCompletionSource<bool>();
                var op = req.SendWebRequest();
                progress.probe = () => op.isDone ? 1f : req.uploadProgress;
                op.completed += _ => done.TrySetResult(true);
                await done.Task;
                progress.probe = null;

                long code = req.responseCode;
                string text = req.downloadHandler != null ? req.downloadHandler.text : "";
                var json = MiniJson.Deserialize(text);
                if (req.result == UnityWebRequest.Result.Success && MiniJson.Bool(json, "ok"))
                {
                    return new BugReportResult { Success = true, Id = MiniJson.Str(json, "id"), HttpCode = code };
                }
                Debug.LogWarning("[BugReporter] Sending failed: HTTP " + code + " " + req.error + " " + text);
                if (req.result == UnityWebRequest.Result.ConnectionError) return Fail(texts.Get("errorNetwork"), code);
                if (code == 429) return Fail(texts.Get("errorTooMany"), code);
                if (code == 413) return Fail(texts.Get("errorTooLarge"), code);
                return Fail(texts.Format("errorServer", code), code);
            }
        }

        static BugReportResult Fail(string message, long code)
        {
            return new BugReportResult { Success = false, Error = message ?? "", HttpCode = code };
        }

        /// <summary>Folder where the Unity player writes crash reports (Windows).</summary>
        public static string CrashDirectory()
        {
            try
            {
                return Path.Combine(Path.GetTempPath(), Application.companyName, Application.productName, "Crashes");
            }
            catch (Exception)
            {
                return "";
            }
        }

        // ------------------------------------------------------------ report document (main thread)

        static Dictionary<string, object> BuildReport(BugReportDraft draft, BugReporterSettings settings)
        {
            BugReportPlayerInfo.Resolve(out string playerName, out string steamId);

            var game = new Dictionary<string, object>
            {
                ["name"] = settings.GameName,
                ["version"] = Application.version,
                ["unity"] = Application.unityVersion,
                ["platform"] = Application.platform.ToString(),
                ["buildGuid"] = Application.buildGUID,
                ["company"] = Application.companyName,
                ["identifier"] = Application.identifier,
                ["devBuild"] = Debug.isDebugBuild,
                ["editor"] = Application.isEditor,
            };

            var player = new Dictionary<string, object> { ["name"] = playerName, ["steamId"] = steamId };
            if (!string.IsNullOrEmpty(steamId)) player["profileUrl"] = "https://steamcommunity.com/profiles/" + steamId;

            var res = Screen.currentResolution;
#if UNITY_2022_2_OR_NEWER
            double hz = res.refreshRateRatio.value;
#else
            double hz = res.refreshRate;
#endif
            var system = new Dictionary<string, object>
            {
                ["os"] = SystemInfo.operatingSystem,
                ["deviceModel"] = SystemInfo.deviceModel,
                ["deviceType"] = SystemInfo.deviceType.ToString(),
                ["cpu"] = SystemInfo.processorType,
                ["cpuCores"] = SystemInfo.processorCount,
                ["cpuMhz"] = SystemInfo.processorFrequency,
                ["ramMb"] = SystemInfo.systemMemorySize,
                ["gpu"] = SystemInfo.graphicsDeviceName,
                ["gpuVendor"] = SystemInfo.graphicsDeviceVendor,
                ["gpuVersion"] = SystemInfo.graphicsDeviceVersion,
                ["vramMb"] = SystemInfo.graphicsMemorySize,
                ["graphicsApi"] = SystemInfo.graphicsDeviceType.ToString(),
                ["shaderLevel"] = SystemInfo.graphicsShaderLevel,
                ["resolution"] = Screen.width + "x" + Screen.height + " @" + Math.Round(hz).ToString(CultureInfo.InvariantCulture) + "Hz",
                ["display"] = res.width + "x" + res.height,
                ["displays"] = Display.displays != null ? Display.displays.Length : 1,
                ["dpi"] = Mathf.RoundToInt(Screen.dpi),
                ["fullscreen"] = Screen.fullScreenMode.ToString(),
                ["quality"] = QualityName(),
                ["vsync"] = QualitySettings.vSyncCount,
                ["targetFps"] = Application.targetFrameRate,
                ["language"] = Application.systemLanguage.ToString(),
                ["culture"] = CultureInfo.CurrentCulture.Name,
            };

            var scenes = new List<object>();
            for (int i = 0; i < SceneManager.sceneCount; i++) scenes.Add(SceneManager.GetSceneAt(i).name);
            var session = new Dictionary<string, object>
            {
                ["scene"] = SceneManager.GetActiveScene().name,
                ["scenes"] = scenes,
                ["playTime"] = (long)Time.realtimeSinceStartup,
                ["timeUtc"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                ["timeLocal"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                ["afterCrash"] = draft.AfterCrash,
            };

            var custom = new Dictionary<string, object>();
            foreach (var kv in BugReporter.CustomFields) custom[kv.Key] = kv.Value;
            foreach (var kv in draft.Custom) custom[kv.Key] = kv.Value;

            return new Dictionary<string, object>
            {
                ["format"] = 1,
                ["title"] = draft.Title ?? "",
                ["description"] = draft.Description ?? "",
                ["email"] = draft.Email ?? "",
                ["game"] = game,
                ["player"] = player,
                ["system"] = system,
                ["session"] = session,
                ["custom"] = custom,
            };
        }

        static string QualityName()
        {
            try
            {
                var names = QualitySettings.names;
                int level = QualitySettings.GetQualityLevel();
                return level >= 0 && level < names.Length ? names[level] : level.ToString();
            }
            catch (Exception)
            {
                return "";
            }
        }

        // ------------------------------------------------------------ files and packing (background thread)

        static byte[] Package(BugReportDraft draft, BugReporterSettings settings, Context ctx, Dictionary<string, object> report)
        {
            var files = new List<BugReportAttachment>();

            if (draft.IncludeScreenshot && draft.ScreenshotJpg != null && draft.ScreenshotJpg.Length > 0)
            {
                files.Add(new BugReportAttachment { name = "screenshot.jpg", kind = "screenshot", data = draft.ScreenshotJpg });
            }

            // logs: current run and the previous one
            if (!string.IsNullOrEmpty(ctx.logPath))
            {
                int tail = Mathf.Max(16, settings.logTailKb) * 1024;
                byte[] log = ReadTail(ctx.logPath, tail);
                if (log != null) files.Add(new BugReportAttachment { name = "Player.log.txt", kind = "log", data = log });
                string prev = Path.Combine(Path.GetDirectoryName(ctx.logPath) ?? "",
                    Path.GetFileNameWithoutExtension(ctx.logPath) + "-prev" + Path.GetExtension(ctx.logPath));
                byte[] prevLog = ReadTail(prev, tail);
                if (prevLog != null) files.Add(new BugReportAttachment { name = "Player-prev.log.txt", kind = "log", data = prevLog });
            }

            byte[] saves = PackSaves(draft, settings, ctx, report);
            if (saves != null) files.Add(new BugReportAttachment { name = "saves.zip", kind = "saves", data = saves });

            if (settings.includeCrashes)
            {
                byte[] crashes = PackCrashes(settings, ctx, report);
                if (crashes != null) files.Add(new BugReportAttachment { name = "crashes.zip", kind = "crash", data = crashes });
            }

            var used = new HashSet<string>(files.Select(f => f.name), StringComparer.OrdinalIgnoreCase) { "report.json" };
            foreach (var extra in draft.Files)
            {
                string name = SafeName(extra.name);
                if (name == null || !used.Add(name))
                {
                    Debug.LogWarning("[BugReporter] Extra file skipped (bad or duplicate name, allowed: txt log json zip png jpg dmp): " + extra.name);
                    continue;
                }
                files.Add(new BugReportAttachment { name = name, kind = "extra", data = extra.data });
            }

            // "RGBR1\n" + header length (uint32 LE) + header JSON {report, files:[{name,size,kind}]} + the files one after another
            var list = new List<object>();
            foreach (var f in files)
            {
                list.Add(new Dictionary<string, object> { ["name"] = f.name, ["size"] = f.data.Length, ["kind"] = f.kind });
            }
            byte[] header = new UTF8Encoding(false).GetBytes(MiniJson.Serialize(new Dictionary<string, object> { ["report"] = report, ["files"] = list }));

            using (var ms = new MemoryStream(header.Length + 16 + files.Sum(f => f.data.Length)))
            {
                ms.Write(Magic, 0, Magic.Length);
                uint len = (uint)header.Length;
                ms.WriteByte((byte)(len & 0xFF));
                ms.WriteByte((byte)((len >> 8) & 0xFF));
                ms.WriteByte((byte)((len >> 16) & 0xFF));
                ms.WriteByte((byte)((len >> 24) & 0xFF));
                ms.Write(header, 0, header.Length);
                foreach (var f in files) ms.Write(f.data, 0, f.data.Length);
                return ms.ToArray();
            }
        }

        static string SafeName(string name)
        {
            string n = Regex.Replace(Path.GetFileName(name ?? ""), "[^A-Za-z0-9._-]", "_");
            if (n.Length == 0 || n.Length > 80 || !char.IsLetterOrDigit(n[0])) return null;
            string ext = Path.GetExtension(n).TrimStart('.').ToLowerInvariant();
            return Array.IndexOf(AllowedExt, ext) >= 0 ? n : null;
        }

        /// <summary>End of a text file (the player keeps its log open, so it is read with sharing).</summary>
        static byte[] ReadTail(string path, int maxBytes)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long start = Math.Max(0, fs.Length - maxBytes);
                    fs.Seek(start, SeekOrigin.Begin);
                    var buf = new byte[(int)(fs.Length - start)];
                    int read = 0;
                    while (read < buf.Length)
                    {
                        int n = fs.Read(buf, read, buf.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (start == 0) return read == buf.Length ? buf : buf.Take(read).ToArray();
                    // cut at a line break and say that the beginning is missing
                    int nl = Array.IndexOf(buf, (byte)'\n', 0, read);
                    int from = nl >= 0 ? nl + 1 : 0;
                    byte[] note = Encoding.UTF8.GetBytes("[... beginning of the log cut off, " + start + " bytes ...]\n");
                    var result = new byte[note.Length + read - from];
                    Buffer.BlockCopy(note, 0, result, 0, note.Length);
                    Buffer.BlockCopy(buf, from, result, note.Length, read - from);
                    return result;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        static byte[] ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                return ms.ToArray();
            }
        }

        static void AddEntry(ZipArchive zip, string name, byte[] data)
        {
            var entry = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Optimal);
            using (var s = entry.Open()) s.Write(data, 0, data.Length);
        }

        static byte[] PackSaves(BugReportDraft draft, BugReporterSettings settings, Context ctx, Dictionary<string, object> report)
        {
            List<BugSaveFile> found = BugReportSaves.Enumerate(settings, ctx.persistentDataPath);
            long budget = Math.Max(1, settings.maxSavesMb) * 1024L * 1024L;
            var listed = new List<object>();
            var skipped = new List<object>();
            int count = 0;

            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    foreach (var f in found.OrderBy(x => x.size))
                    {
                        if (f.size > budget)
                        {
                            skipped.Add(new Dictionary<string, object> { ["path"] = f.EntryName, ["size"] = f.size, ["why"] = "over the size limit" });
                            continue;
                        }
                        byte[] data;
                        try
                        {
                            data = ReadShared(f.fullPath);
                        }
                        catch (Exception e)
                        {
                            skipped.Add(new Dictionary<string, object> { ["path"] = f.EntryName, ["size"] = f.size, ["why"] = e.GetType().Name });
                            continue;
                        }
                        budget -= data.Length;
                        AddEntry(zip, f.EntryName, data);
                        listed.Add(new Dictionary<string, object>
                        {
                            ["path"] = f.EntryName, ["size"] = data.Length,
                            ["modified"] = f.modifiedUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                        });
                        count++;
                    }
                    foreach (var extra in draft.SaveEntries)
                    {
                        string name = "extra/" + extra.name;
                        AddEntry(zip, name, extra.data);
                        listed.Add(new Dictionary<string, object> { ["path"] = name, ["size"] = extra.data.Length });
                        count++;
                    }
                }

                var roots = new List<object>();
                for (int i = 0; i < settings.saveRoots.Count; i++)
                {
                    var r = settings.saveRoots[i];
                    roots.Add(new Dictionary<string, object> { ["index"] = i, ["kind"] = r.kind.ToString(), ["path"] = r.path ?? "" });
                }
                report["saves"] = new Dictionary<string, object>
                {
                    ["current"] = BugReportSaves.DescribeCurrent(draft.CurrentSave, found),
                    ["roots"] = roots,
                    ["files"] = listed,
                    ["skipped"] = skipped,
                };
                return count > 0 ? ms.ToArray() : null;
            }
        }

        static byte[] PackCrashes(BugReporterSettings settings, Context ctx, Dictionary<string, object> report)
        {
            try
            {
                if (string.IsNullOrEmpty(ctx.crashDir) || !Directory.Exists(ctx.crashDir)) return null;
                var limit = DateTime.UtcNow.AddDays(-Math.Max(1, settings.crashMaxAgeDays));
                var dirs = new DirectoryInfo(ctx.crashDir).GetDirectories()
                    .Where(d => d.LastWriteTimeUtc >= limit)
                    .OrderByDescending(d => d.LastWriteTimeUtc)
                    .Take(Math.Max(0, settings.maxCrashes))
                    .ToList();
                if (dirs.Count == 0) return null;

                long budget = MaxCrashBytes;
                var names = new List<object>();
                int count = 0;
                using (var ms = new MemoryStream())
                {
                    using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    {
                        foreach (var dir in dirs)
                        {
                            names.Add(dir.Name);
                            foreach (var file in dir.GetFiles())
                            {
                                if (file.Length > MaxCrashFile || file.Length > budget) continue;
                                try
                                {
                                    byte[] data = ReadShared(file.FullName);
                                    budget -= data.Length;
                                    AddEntry(zip, dir.Name + "/" + file.Name, data);
                                    count++;
                                }
                                catch (Exception)
                                {
                                    // unreadable crash file — skip
                                }
                            }
                        }
                    }
                    report["crashes"] = names;
                    return count > 0 ? ms.ToArray() : null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
