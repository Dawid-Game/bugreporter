using System;
using System.Collections.Generic;

namespace RubensGames.BugReporting
{
    /// <summary>A file attached to a report.</summary>
    public sealed class BugReportAttachment
    {
        public string name;
        public string kind;
        public byte[] data;
    }

    /// <summary>
    /// Everything that goes into one report besides what the package collects by itself.
    /// The game can add its own data in the <see cref="BugReporter.Collecting"/> event.
    /// </summary>
    public sealed class BugReportDraft
    {
        public string Title = "";
        public string Description = "";
        public string Email = "";
        public bool IncludeScreenshot = true;
        /// <summary>JPG taken when the window was opened (before the window was visible).</summary>
        public byte[] ScreenshotJpg;
        /// <summary>Which save the player is on: a file path, a file name or any label (slot name). Filled from BugReporter.CurrentSaveProvider.</summary>
        public string CurrentSave = "";
        /// <summary>Extra lines shown in the task, e.g. "Mode" = "Endless".</summary>
        public readonly Dictionary<string, string> Custom = new Dictionary<string, string>();
        /// <summary>Extra files sent next to the logs (shown as separate attachments).</summary>
        public readonly List<BugReportAttachment> Files = new List<BugReportAttachment>();
        /// <summary>Extra entries added to saves.zip (for saves that are not plain files, e.g. PlayerPrefs dumped to JSON).</summary>
        public readonly List<BugReportAttachment> SaveEntries = new List<BugReportAttachment>();
        /// <summary>Set when the report is about a crash from the previous run.</summary>
        public bool AfterCrash;

        /// <summary>Attach an extra file. Allowed extensions: txt, log, json, zip, png, jpg, dmp.</summary>
        public void AddFile(string name, byte[] data)
        {
            if (string.IsNullOrEmpty(name) || data == null) throw new ArgumentException("name and data are required");
            Files.Add(new BugReportAttachment { name = name, kind = "extra", data = data });
        }

        /// <summary>Add data to saves.zip under extra/&lt;path&gt;.</summary>
        public void AddSaveEntry(string path, byte[] data)
        {
            if (string.IsNullOrEmpty(path) || data == null) throw new ArgumentException("path and data are required");
            SaveEntries.Add(new BugReportAttachment { name = path.Replace('\\', '/').TrimStart('/'), kind = "saves", data = data });
        }
    }

    public sealed class BugReportResult
    {
        public bool Success;
        /// <summary>Task id on the board, e.g. BUG-12.</summary>
        public string Id = "";
        /// <summary>Message for the player (already translated) when Success is false.</summary>
        public string Error = "";
        public long HttpCode;
    }
}
