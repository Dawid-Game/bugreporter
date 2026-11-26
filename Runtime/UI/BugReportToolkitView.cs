using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace RubensGames.BugReporting
{
    /// <summary>
    /// Default report window, built with UI Toolkit from Resources/RubensBugReporter/BugReportWindow.uxml
    /// and BugReportStyle.uss. Restyle it with settings.customStyle (USS) or replace the layout with
    /// settings.customLayout (UXML) — elements are found by name, every element is optional:
    ///   rgbr-root, rgbr-window, rgbr-heading, rgbr-intro,
    ///   rgbr-title-label, rgbr-title, rgbr-description-label, rgbr-description, rgbr-email-label, rgbr-email, rgbr-email-row,
    ///   rgbr-screenshot, rgbr-include-screenshot, rgbr-attachments-info,
    ///   rgbr-status, rgbr-progress, rgbr-progress-fill, rgbr-privacy, rgbr-cancel, rgbr-send
    /// The element rgbr-window gets one of the classes rgbr-state-editing / -sending / -sent / -failed.
    /// </summary>
    public class BugReportToolkitView : IBugReportView
    {
        public const string ResourceFolder = "RubensBugReporter/";

        GameObject _go;
        GameObject _eventSystem;
        PanelSettings _panel;
        BugReportSession _session;
        VisualElement _root, _window, _progress, _progressFill;
        TextField _title, _description, _email;
        Toggle _includeScreenshot;
        Label _status;
        Button _send, _cancel;

        public void Show(BugReportSession session)
        {
            _session = session;
            var settings = session.Settings;

            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.name = "Bug Report Panel";
            _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ResourceFolder + "BugReporterTheme");
            _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panel.referenceResolution = new Vector2Int(1920, 1080);
            _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panel.match = 1f;
            _panel.sortingOrder = settings.sortingOrder;

            _go = new GameObject("[Bug Report Window]");
            _go.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_go);
            var doc = _go.AddComponent<UIDocument>();
            doc.panelSettings = _panel;
            doc.visualTreeAsset = settings.customLayout != null
                ? settings.customLayout
                : Resources.Load<VisualTreeAsset>(ResourceFolder + "BugReportWindow");
            _go.SetActive(true);

            _root = doc.rootVisualElement;
            if (_root == null) throw new InvalidOperationException("Bug report window could not be created (no UI Toolkit panel).");
            var style = Resources.Load<StyleSheet>(ResourceFolder + "BugReportStyle");
            if (style != null) _root.styleSheets.Add(style);
            if (settings.customStyle != null) _root.styleSheets.Add(settings.customStyle);

            Bind(settings);
            _session.Changed += Refresh;
            Refresh();
            EnsureEventSystem();
        }

        public void Hide()
        {
            if (_session != null) _session.Changed -= Refresh;
            _session = null;
            if (_go != null) UnityEngine.Object.Destroy(_go);
            if (_panel != null) UnityEngine.Object.Destroy(_panel);
            if (_eventSystem != null) UnityEngine.Object.Destroy(_eventSystem);
            _go = null;
            _panel = null;
            _eventSystem = null;
        }

        void Bind(BugReporterSettings settings)
        {
            var texts = settings.texts;
            var draft = _session.Draft;
            _window = _root.Q("rgbr-window") ?? _root;

            SetText("rgbr-heading", texts.Get("heading"));
            SetText("rgbr-intro", texts.Get("intro"));
            SetText("rgbr-title-label", texts.Get("titleLabel"));
            SetText("rgbr-description-label", texts.Get("descriptionLabel"));
            SetText("rgbr-email-label", texts.Get("emailLabel"));
            SetText("rgbr-attachments-info", texts.Get("attachmentsInfo"));

            _title = _root.Q<TextField>("rgbr-title");
            if (_title != null)
            {
                _title.value = draft.Title ?? "";
                _title.RegisterValueChangedCallback(e => { draft.Title = e.newValue; _session?.ClearError(); });
            }
            _description = _root.Q<TextField>("rgbr-description");
            if (_description != null)
            {
                _description.multiline = true;
                _description.value = draft.Description ?? "";
                _description.RegisterValueChangedCallback(e => { draft.Description = e.newValue; _session?.ClearError(); });
            }
            _email = _root.Q<TextField>("rgbr-email");
            if (_email != null)
            {
                _email.value = draft.Email ?? "";
                _email.RegisterValueChangedCallback(e => { draft.Email = e.newValue; _session?.ClearError(); });
            }
            if (!settings.showEmailField)
            {
                draft.Email = "";
                var row = _root.Q("rgbr-email-row");
                if (row != null) row.style.display = DisplayStyle.None;
                else
                {
                    if (_email != null) _email.style.display = DisplayStyle.None;
                    var label = _root.Q("rgbr-email-label");
                    if (label != null) label.style.display = DisplayStyle.None;
                }
            }

            var shot = _root.Q("rgbr-screenshot");
            _includeScreenshot = _root.Q<Toggle>("rgbr-include-screenshot");
            bool hasShot = _session.ScreenshotPreview != null;
            if (shot != null)
            {
                if (!hasShot) shot.style.display = DisplayStyle.None;
                else if (shot is Image image)
                {
                    image.image = _session.ScreenshotPreview;
                    image.scaleMode = ScaleMode.ScaleToFit;
                }
                else shot.style.backgroundImage = new StyleBackground(_session.ScreenshotPreview);
            }
            if (_includeScreenshot != null)
            {
                _includeScreenshot.text = texts.Get("includeScreenshot");
                _includeScreenshot.value = draft.IncludeScreenshot;
                _includeScreenshot.style.display = hasShot ? DisplayStyle.Flex : DisplayStyle.None;
                _includeScreenshot.RegisterValueChangedCallback(e =>
                {
                    draft.IncludeScreenshot = e.newValue;
                    if (shot != null) shot.style.opacity = e.newValue ? 1f : 0.25f;
                });
            }

            _status = _root.Q<Label>("rgbr-status");
            _progress = _root.Q("rgbr-progress");
            _progressFill = _root.Q("rgbr-progress-fill");

            var privacy = _root.Q<Button>("rgbr-privacy");
            if (privacy != null)
            {
                privacy.text = texts.Get("privacy");
                if (string.IsNullOrEmpty(settings.privacyUrl)) privacy.style.display = DisplayStyle.None;
                else privacy.clicked += () => Application.OpenURL(settings.privacyUrl);
            }
            _cancel = _root.Q<Button>("rgbr-cancel");
            if (_cancel != null) _cancel.clicked += () => { if (_session != null && _session.State != BugReportState.Sending) _session.Close(); };
            _send = _root.Q<Button>("rgbr-send");
            if (_send != null)
            {
                _send.text = texts.Get("send");
                _send.clicked += () => _session?.Submit();
            }

            _root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape && _session != null && _session.State != BugReportState.Sending) _session.Close();
            }, TrickleDown.TrickleDown);

            // progress of the upload is polled; the scheduler runs on real time, so a paused game is fine
            _root.schedule.Execute(UpdateProgress).Every(100);
            if (_title != null) _title.schedule.Execute(() => _title.Focus()).StartingIn(50);
        }

        void SetText(string name, string text)
        {
            var el = _root.Q<TextElement>(name);
            if (el == null) return;
            el.text = text;
            if (string.IsNullOrEmpty(text)) el.style.display = DisplayStyle.None;
        }

        void Refresh()
        {
            if (_session == null || _root == null) return;
            var state = _session.State;
            var texts = _session.Texts;

            foreach (BugReportState s in Enum.GetValues(typeof(BugReportState)))
            {
                _window.EnableInClassList("rgbr-state-" + s.ToString().ToLowerInvariant(), s == state);
            }
            bool editable = state == BugReportState.Editing || state == BugReportState.Failed;
            _title?.SetEnabled(editable);
            _description?.SetEnabled(editable);
            _email?.SetEnabled(editable);
            _includeScreenshot?.SetEnabled(editable);

            if (_send != null)
            {
                _send.SetEnabled(editable);
                _send.style.display = state == BugReportState.Sent ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (_cancel != null)
            {
                _cancel.text = texts.Get(state == BugReportState.Sent ? "close" : "cancel");
                _cancel.SetEnabled(state != BugReportState.Sending);
            }
            if (_status != null)
            {
                _status.text = state == BugReportState.Sending ? _session.SendingText() : _session.StatusText;
                _status.EnableInClassList("rgbr-status--error", _session.StatusIsError);
                _status.EnableInClassList("rgbr-status--ok", state == BugReportState.Sent);
            }
            if (_progress != null) _progress.style.display = state == BugReportState.Sending ? DisplayStyle.Flex : DisplayStyle.None;
            UpdateProgress();
        }

        void UpdateProgress()
        {
            if (_session == null || _session.State != BugReportState.Sending) return;
            if (_status != null) _status.text = _session.SendingText();
            if (_progressFill != null) _progressFill.style.width = Length.Percent(Mathf.Clamp01(_session.Progress) * 100f);
        }

        // Before Unity 2023.2, UI Toolkit reads the new Input System only through an EventSystem with
        // InputSystemUIInputModule. If the game has none (and the old input is off), add one for the time the window is open.
        void EnsureEventSystem()
        {
#if !UNITY_2023_2_OR_NEWER && ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            try
            {
                var esType = Type.GetType("UnityEngine.EventSystems.EventSystem, UnityEngine.UI");
                var moduleType = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
                if (esType == null || moduleType == null) return;
                var current = esType.GetProperty("current")?.GetValue(null) as UnityEngine.Object;
                if (current != null) return;
                _eventSystem = new GameObject("[Bug Report EventSystem]");
                UnityEngine.Object.DontDestroyOnLoad(_eventSystem);
                _eventSystem.AddComponent(esType);
                var module = _eventSystem.AddComponent(moduleType);
                moduleType.GetMethod("AssignDefaultActions")?.Invoke(module, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[BugReporter] Could not create an EventSystem for the report window: " + e.Message);
            }
#endif
        }
    }
}
