using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubensGames.BugReporting
{
    public enum BugSaveRootKind
    {
        /// <summary>Application.persistentDataPath (+ optional sub folder).</summary>
        PersistentDataPath,
        /// <summary>Absolute path; environment variables like %USERPROFILE% are expanded.</summary>
        AbsolutePath,
    }

    /// <summary>One place where the game keeps its save files.</summary>
    [Serializable]
    public class BugSaveRoot
    {
        public BugSaveRootKind kind = BugSaveRootKind.PersistentDataPath;
        [Tooltip("Sub folder inside the root (empty = the root itself). For AbsolutePath: the full path.")]
        public string path = "";
        [Tooltip("File name pattern, e.g. * or *.sav")]
        public string searchPattern = "*";
        public bool recursive = true;
    }

    /// <summary>
    /// Project configuration of the bug reporter. One asset per project, kept in
    /// Assets/Resources/RubensBugReporterSettings.asset (created by Tools ▸ Rubens Bug Reporter ▸ Setup).
    /// </summary>
    public class BugReporterSettings : ScriptableObject
    {
        public const string ResourceName = "RubensBugReporterSettings";

        [Header("Server")]
        [Tooltip("Address of the studio server (no trailing slash).")]
        public string serverUrl = "https://rubensgames.dev";
        [Tooltip("Name of the task board in the Organizer that receives the reports, e.g. OVERTAKE BUG REPORT.")]
        public string boardName = "";
        [Tooltip("Board id on the server — filled in by Setup.")]
        public string boardId = "";
        [Tooltip("Key the game sends with every report — filled in by Setup. It only allows adding reports to this one board.")]
        public string submitKey = "";

        [Header("Game")]
        [Tooltip("Game name shown in the report. Empty = Application.productName.")]
        public string gameName = "";

        [Header("Opening the window")]
        [Tooltip("Open the report window with a key. Turn off if the game opens it from its own menu (BugReporter.Open()).")]
        public bool enableHotkey = true;
        public KeyCode hotkey = KeyCode.F8;
        [Tooltip("Set Time.timeScale to 0 while the window is open. Off by default: the game keeps running behind the window.")]
        public bool pauseWhileOpen = false;
        [Tooltip("Unlock and show the mouse cursor while the window is open.")]
        public bool showCursorWhileOpen = true;
        [Tooltip("After a crash, open the window on the next launch with the crash files attached.")]
        public bool askAfterCrash = false;

        [Header("Screenshot")]
        [Tooltip("Screenshots taller than this are scaled down (1080 = Full HD).")]
        public int screenshotMaxHeight = 1080;
        [Range(30, 100)] public int screenshotJpgQuality = 80;

        [Header("Logs and crashes")]
        [Tooltip("How much of the end of Player.log / Player-prev.log is sent (KB each).")]
        public int logTailKb = 2048;
        public bool includeCrashes = true;
        [Tooltip("How many most recent crash folders are attached.")]
        public int maxCrashes = 3;
        [Tooltip("Crash folders older than this are skipped.")]
        public int crashMaxAgeDays = 14;

        [Header("Save files")]
        [Tooltip("Where the save files are. Default: everything in Application.persistentDataPath.")]
        public List<BugSaveRoot> saveRoots = new List<BugSaveRoot> { new BugSaveRoot() };
        [Tooltip("Files skipped inside the save roots (path relative to the root, * and ? wildcards, / as separator).")]
        public List<string> saveExcludes = new List<string>
        {
            "Player.log", "Player-prev.log", "Unity/*", "Crashes/*", "*.tmp", "*.log", "steam_autocloud.vdf",
        };
        [Tooltip("Limit of save data in one report (MB, before compression). Smallest files go first; the rest is listed as skipped.")]
        public int maxSavesMb = 25;

        [Header("Form")]
        public bool showEmailField = true;
        public bool requireDescription = true;
        [Tooltip("Opened by the privacy link in the window. Empty = no link.")]
        public string privacyUrl = "https://rubensgames.dev/privacy";
        public BugReportTexts texts = new BugReportTexts();

        [Header("Look of the window")]
        [Tooltip("Optional: own layout (UXML) for the default window. Element names must stay the same — see the bug-reporter-custom-ui skill.")]
        public VisualTreeAsset customLayout;
        [Tooltip("Optional: extra style sheet (USS) applied on top of the default one — the easiest way to match the game's look.")]
        public StyleSheet customStyle;
        [Tooltip("Optional: prefab with a component implementing IBugReportView (e.g. a uGUI window). Replaces the default window completely.")]
        public GameObject customViewPrefab;
        [Tooltip("Sorting order of the default window (higher = on top of other UI Toolkit panels).")]
        public int sortingOrder = 30000;

        public bool IsConfigured =>
            !string.IsNullOrEmpty(serverUrl) && !string.IsNullOrEmpty(boardId) && !string.IsNullOrEmpty(submitKey);

        public string GameName => string.IsNullOrEmpty(gameName) ? Application.productName : gameName;

        public string ServerUrl => (serverUrl ?? "").Trim().TrimEnd('/');

        static BugReporterSettings _instance;

        /// <summary>The project's settings asset, or null when Setup has not been done yet.</summary>
        public static BugReporterSettings Instance
        {
            get
            {
                if (_instance == null) _instance = Resources.Load<BugReporterSettings>(ResourceName);
                return _instance;
            }
        }
    }
}
