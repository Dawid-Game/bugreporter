using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RubensGames.BugReporting
{
    /// <summary>
    /// Tells the game that it was started in the editor on the saves from a bug report
    /// (Tools ▸ Rubens Bug Reporter ▸ Bug Reports ▸ "Play on this save").
    /// The save files are already in place when the game starts; use this to pick the right slot:
    /// <code>
    /// if (BugReplay.IsActive &amp;&amp; BugReplay.CurrentSave != "") SaveSystem.LoadSlot(BugReplay.CurrentSave);
    /// </code>
    /// Always inactive in builds.
    /// </summary>
    public static class BugReplay
    {
        /// <summary>Folder (inside the project's Library) where reports are downloaded and the replay state is kept.</summary>
        public const string LibraryFolder = "Library/RubensBugReports";
        public const string StateFile = "replay.json";

        public static bool IsActive { get; private set; }
        /// <summary>Task id of the report being replayed, e.g. BUG-12.</summary>
        public static string TaskId { get; private set; } = "";
        /// <summary>
        /// The save the player was on. When the game reported a file, this is its full path on this machine;
        /// otherwise the label the game reported (slot name).
        /// </summary>
        public static string CurrentSave { get; private set; } = "";
        /// <summary>The current save exactly as stored in the report.</summary>
        public static string CurrentSaveRaw { get; private set; } = "";
        /// <summary>Folder with the downloaded report files (report.json, logs, screenshot).</summary>
        public static string ReportFolder { get; private set; } = "";
        /// <summary>The parsed report.json (game, player, system, session, custom…), or null.</summary>
        public static Dictionary<string, object> Report { get; private set; }

        /// <summary>Path of the state file for a project folder.</summary>
        public static string StatePath(string projectFolder)
        {
            return Path.Combine(projectFolder, LibraryFolder, StateFile);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Load()
        {
            IsActive = false;
            TaskId = CurrentSave = CurrentSaveRaw = ReportFolder = "";
            Report = null;
#if UNITY_EDITOR
            try
            {
                string project = Path.GetDirectoryName(Application.dataPath);
                string file = StatePath(project);
                if (!File.Exists(file)) return;
                var state = MiniJson.Obj(MiniJson.Deserialize(File.ReadAllText(file)));
                if (state == null) return;
                TaskId = MiniJson.Str(state, "task");
                CurrentSave = MiniJson.Str(state, "currentSave");
                CurrentSaveRaw = MiniJson.Str(state, "currentSaveRaw");
                ReportFolder = MiniJson.Str(state, "folder");
                string reportFile = Path.Combine(ReportFolder, "report.json");
                if (File.Exists(reportFile)) Report = MiniJson.Obj(MiniJson.Deserialize(File.ReadAllText(reportFile)));
                IsActive = true;
                Debug.Log("[BugReporter] Playing on the saves from report " + TaskId +
                          (CurrentSave.Length > 0 ? " (current save: " + CurrentSave + ")" : ""));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[BugReporter] Could not read the replay state: " + e.Message);
            }
#endif
        }
    }
}
