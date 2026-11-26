using System;
using System.Text.RegularExpressions;
using UnityEngine;

namespace RubensGames.BugReporting
{
    public enum BugReportState
    {
        Editing,
        Sending,
        Sent,
        Failed,
    }

    /// <summary>
    /// A window showing the report form. Implement it to give the game its own window
    /// (uGUI, UI Toolkit, anything): draw the fields of the session, call session.Submit() / session.Close().
    /// </summary>
    public interface IBugReportView
    {
        /// <summary>Show the window for this session. Called once per opening.</summary>
        void Show(BugReportSession session);
        /// <summary>Remove the window. Called once when the session ends.</summary>
        void Hide();
    }

    /// <summary>
    /// One opening of the report window: the form data, the screenshot and the sending state.
    /// The view reads and writes the public fields and reacts to <see cref="Changed"/>.
    /// </summary>
    public sealed class BugReportSession
    {
        public readonly BugReporterSettings Settings;
        public readonly BugReportDraft Draft;
        /// <summary>Screenshot for a preview (can be null). Destroyed when the window closes.</summary>
        public Texture2D ScreenshotPreview { get; internal set; }

        public BugReportState State { get; private set; } = BugReportState.Editing;
        /// <summary>Text for the player about the current state: validation error, progress, result.</summary>
        public string StatusText { get; private set; } = "";
        public bool StatusIsError { get; private set; }
        /// <summary>Task id after a successful send, e.g. BUG-12.</summary>
        public string ReportId { get; private set; } = "";
        /// <summary>0..1 while State is Sending.</summary>
        public float Progress => _progress != null && _progress.Stage == "sending" ? _progress.Upload : 0f;

        /// <summary>State, StatusText or ReportId changed — refresh the window.</summary>
        public event Action Changed;

        public BugReportTexts Texts => Settings.texts;

        BugReportProgress _progress;
        readonly Action _close;

        internal BugReportSession(BugReporterSettings settings, BugReportDraft draft, Action close)
        {
            Settings = settings;
            Draft = draft;
            _close = close;
        }

        /// <summary>Returns the first problem with the form (text for the player) or null when it can be sent.</summary>
        public string Validate()
        {
            if (string.IsNullOrWhiteSpace(Draft.Title)) return Texts.Get("errorTitle");
            if (Settings.requireDescription && string.IsNullOrWhiteSpace(Draft.Description)) return Texts.Get("errorDescription");
            string mail = (Draft.Email ?? "").Trim();
            if (mail.Length > 0 && !Regex.IsMatch(mail, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) return Texts.Get("errorEmail");
            return null;
        }

        /// <summary>Validate and send. Safe to call again after a failure.</summary>
        public async void Submit()
        {
            if (State == BugReportState.Sending || State == BugReportState.Sent) return;
            string problem = Validate();
            if (problem != null)
            {
                Set(BugReportState.Editing, problem, true);
                return;
            }
            Draft.Title = Draft.Title.Trim();
            Draft.Email = (Draft.Email ?? "").Trim();
            BugReporter.RememberEmail(Draft.Email);

            _progress = new BugReportProgress();
            Set(BugReportState.Sending, Texts.Get("preparing"), false);
            BugReportResult result;
            try
            {
                BugReporter.RaiseCollecting(Draft);
                result = await BugReportSender.SendAsync(Draft, Settings, _progress);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                result = new BugReportResult { Success = false, Error = e.Message };
            }
            if (result.Success)
            {
                ReportId = result.Id;
                Set(BugReportState.Sent, Texts.Format("sent", result.Id), false);
            }
            else
            {
                Set(BugReportState.Failed, Texts.Format("failed", result.Error), true);
            }
            BugReporter.RaiseSent(result);
        }

        /// <summary>Remove a validation error once the player starts fixing the form.</summary>
        public void ClearError()
        {
            if (State == BugReportState.Editing && StatusIsError) Set(BugReportState.Editing, "", false);
        }

        /// <summary>Text to show while sending ("Preparing…" / "Sending… 42%").</summary>
        public string SendingText()
        {
            if (_progress == null || _progress.Stage != "sending") return Texts.Get("preparing");
            return Texts.Format("sending", Mathf.RoundToInt(_progress.Upload * 100f));
        }

        /// <summary>Close the window (cancel, or "Close" after sending).</summary>
        public void Close()
        {
            _close?.Invoke();
        }

        void Set(BugReportState state, string text, bool error)
        {
            State = state;
            StatusText = text ?? "";
            StatusIsError = error;
            try { Changed?.Invoke(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
