using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace RubensGames.BugReporting
{
    /// <summary>
    /// Entry point of the bug reporter.
    /// <code>
    /// BugReporter.Open();                                   // e.g. from a "Report a bug" button
    /// BugReporter.CurrentSaveProvider = () => SaveSystem.CurrentSlotPath;
    /// BugReporter.Collecting += draft => draft.Custom["Mode"] = GameMode.Current.ToString();
    /// </code>
    /// </summary>
    public static class BugReporter
    {
        /// <summary>Settings asset of the project (null before Setup).</summary>
        public static BugReporterSettings Settings => BugReporterSettings.Instance;

        public static bool IsOpen => _session != null || _opening;

        /// <summary>Returns the save the player is currently on: a file path, a file name or a slot label.</summary>
        public static Func<string> CurrentSaveProvider;

        /// <summary>Translate window texts: (key, english default) => text. The key is a field name of BugReportTexts.</summary>
        public static Func<string, string, string> Localize;

        /// <summary>Creates the window. Set it to use a custom window built in code; otherwise settings.customViewPrefab or the default UI Toolkit window is used.</summary>
        public static Func<IBugReportView> ViewFactory;

        /// <summary>Just before the screenshot is taken — the game can write its current state to disk here.</summary>
        public static event Action Opening;
        /// <summary>The window is visible. Block gameplay input while <see cref="IsOpen"/>.</summary>
        public static event Action Opened;
        public static event Action Closed;
        /// <summary>Just before the report is packed — add custom fields and files to the draft.</summary>
        public static event Action<BugReportDraft> Collecting;
        /// <summary>A send attempt finished (successfully or not).</summary>
        public static event Action<BugReportResult> Sent;

        /// <summary>Lines added to every report, e.g. SetCustomField("Branch", "beta").</summary>
        public static void SetCustomField(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (value == null) _customFields.Remove(key);
            else _customFields[key] = value;
        }

        /// <summary>Player name and Steam id, when auto-detection (Steamworks.NET / Facepunch) is not enough.</summary>
        public static void SetPlayer(string name, string steamId)
        {
            BugReportPlayerInfo.OverrideName = name;
            BugReportPlayerInfo.OverrideSteamId = steamId;
        }

        /// <summary>Take a screenshot and open the report window.</summary>
        public static void Open()
        {
            Open(null);
        }

        /// <summary>Open the window with a prepared draft (pre-filled title, custom data).</summary>
        public static void Open(BugReportDraft draft)
        {
            if (IsOpen) return;
            var settings = Settings;
            if (settings == null)
            {
                Debug.LogWarning("[BugReporter] No settings asset. Run Tools ▸ Rubens Bug Reporter ▸ Setup.");
                return;
            }
            if (!Application.isPlaying) return;
            _opening = true;
            Runner.Instance.StartCoroutine(OpenRoutine(settings, draft ?? new BugReportDraft()));
        }

        public static void Close()
        {
            if (_session == null) return;
            var session = _session;
            _session = null;
            try { _view?.Hide(); }
            catch (Exception e) { Debug.LogException(e); }
            _view = null;
            if (session.ScreenshotPreview != null) UnityEngine.Object.Destroy(session.ScreenshotPreview);

            if (_restoreTime) Time.timeScale = _savedTimeScale;
            if (_restoreCursor)
            {
                Cursor.lockState = _savedLock;
                Cursor.visible = _savedVisible;
            }
            _restoreTime = _restoreCursor = false;
            Safe(Closed);
        }

        // ------------------------------------------------------------ internals

        static readonly Dictionary<string, string> _customFields = new Dictionary<string, string>();
        static BugReportSession _session;
        static IBugReportView _view;
        static bool _opening;
        static bool _restoreTime, _restoreCursor;
        static float _savedTimeScale;
        static CursorLockMode _savedLock;
        static bool _savedVisible;
        const string EmailPref = "RubensBugReporter.email";
        const string CrashPref = "RubensBugReporter.lastCrash";

        internal static IEnumerable<KeyValuePair<string, string>> CustomFields => _customFields;

        internal static void RaiseCollecting(BugReportDraft draft)
        {
            var handlers = Collecting;
            if (handlers == null) return;
            foreach (Action<BugReportDraft> h in handlers.GetInvocationList())
            {
                try { h(draft); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        internal static void RaiseSent(BugReportResult result)
        {
            var handlers = Sent;
            if (handlers == null) return;
            foreach (Action<BugReportResult> h in handlers.GetInvocationList())
            {
                try { h(result); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        internal static void RememberEmail(string email)
        {
            PlayerPrefs.SetString(EmailPref, email ?? "");
        }

        static void Safe(Action a)
        {
            if (a == null) return;
            foreach (Action h in a.GetInvocationList())
            {
                try { h(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        static IEnumerator OpenRoutine(BugReporterSettings settings, BugReportDraft draft)
        {
            Safe(Opening);

            // the screenshot is taken before the window exists, so the window is never in it
            yield return new WaitForEndOfFrame();
            Texture2D shot = null;
            try
            {
                shot = BugReportScreenshot.Capture(settings.screenshotMaxHeight);
                if (shot != null) draft.ScreenshotJpg = shot.EncodeToJPG(Mathf.Clamp(settings.screenshotJpgQuality, 30, 100));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[BugReporter] Screenshot failed: " + e.Message);
            }

            if (string.IsNullOrEmpty(draft.CurrentSave) && CurrentSaveProvider != null)
            {
                try { draft.CurrentSave = CurrentSaveProvider() ?? ""; }
                catch (Exception e) { Debug.LogException(e); }
            }
            if (string.IsNullOrEmpty(draft.Email)) draft.Email = PlayerPrefs.GetString(EmailPref, "");

            var session = new BugReportSession(settings, draft, Close) { ScreenshotPreview = shot };
            IBugReportView view = null;
            try
            {
                view = CreateView(settings);
                _session = session;
                _view = view;
                if (settings.pauseWhileOpen)
                {
                    _savedTimeScale = Time.timeScale;
                    Time.timeScale = 0f;
                    _restoreTime = true;
                }
                if (settings.showCursorWhileOpen)
                {
                    _savedLock = Cursor.lockState;
                    _savedVisible = Cursor.visible;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    _restoreCursor = true;
                }
                view.Show(session);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _opening = false;
                if (_session != null) Close();
                else if (shot != null) UnityEngine.Object.Destroy(shot);
                yield break;
            }
            _opening = false;
            Safe(Opened);
        }

        static IBugReportView CreateView(BugReporterSettings settings)
        {
            if (ViewFactory != null)
            {
                var custom = ViewFactory();
                if (custom != null) return custom;
            }
            if (settings.customViewPrefab != null)
            {
                var go = UnityEngine.Object.Instantiate(settings.customViewPrefab);
                UnityEngine.Object.DontDestroyOnLoad(go);
                var view = go.GetComponentInChildren<IBugReportView>(true);
                if (view != null) return view;
                Debug.LogError("[BugReporter] customViewPrefab has no component implementing IBugReportView — using the default window.");
                UnityEngine.Object.Destroy(go);
            }
            return new BugReportToolkitView();
        }

        // ------------------------------------------------------------ crash from the previous run

        /// <summary>
        /// True when the player crashed since the last check (a new folder in the crash directory).
        /// Each crash is reported once.
        /// </summary>
        public static bool TryGetNewCrash(out string crashFolder)
        {
            crashFolder = null;
            try
            {
                string dir = BugReportSender.CrashDirectory();
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
                var newest = new DirectoryInfo(dir).GetDirectories().OrderByDescending(d => d.LastWriteTimeUtc).FirstOrDefault();
                if (newest == null) return false;
                string last = PlayerPrefs.GetString(CrashPref, "");
                PlayerPrefs.SetString(CrashPref, newest.Name);
                if (last == newest.Name) return false;
                if ((DateTime.UtcNow - newest.LastWriteTimeUtc).TotalDays > 2) return false;
                crashFolder = newest.FullName;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ------------------------------------------------------------ hidden object: hotkey, coroutines

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            // play mode without domain reload: start clean
            _session = null;
            _view = null;
            _opening = false;
            _restoreTime = _restoreCursor = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var settings = Settings;
            if (settings == null) return;
            var runner = Runner.Instance;
            if (settings.askAfterCrash && !Application.isEditor && TryGetNewCrash(out _))
            {
                runner.StartCoroutine(OpenAfterCrash());
            }
        }

        static IEnumerator OpenAfterCrash()
        {
            yield return new WaitForSecondsRealtime(1.5f);
            Open(new BugReportDraft { AfterCrash = true, Title = "Crash" });
        }

        sealed class Runner : MonoBehaviour
        {
            static Runner _instance;

            public static Runner Instance
            {
                get
                {
                    if (_instance == null)
                    {
                        var go = new GameObject("[Rubens Bug Reporter]") { hideFlags = HideFlags.HideInHierarchy };
                        DontDestroyOnLoad(go);
                        _instance = go.AddComponent<Runner>();
                    }
                    return _instance;
                }
            }

            void Update()
            {
                var settings = Settings;
                if (settings == null || !settings.enableHotkey || IsOpen) return;
                if (BugReportInput.WasPressed(settings.hotkey)) Open();
            }

            void OnDestroy()
            {
                if (_instance == this) _instance = null;
            }
        }
    }
}
