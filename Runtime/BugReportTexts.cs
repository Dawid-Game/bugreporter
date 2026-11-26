using System;
using UnityEngine;

namespace RubensGames.BugReporting
{
    /// <summary>
    /// Every text the player sees. Edit them in the settings asset, or translate at runtime
    /// by assigning <see cref="BugReporter.Localize"/> (it receives the field name as the key).
    /// </summary>
    [Serializable]
    public class BugReportTexts
    {
        public string heading = "Report a bug";
        [TextArea] public string intro = "Tell us what went wrong. Your report goes straight to the developers.";
        public string titleLabel = "Title";
        public string descriptionLabel = "What happened?";
        public string emailLabel = "E-mail (optional, if you want a reply)";
        public string includeScreenshot = "Attach screenshot";
        [TextArea] public string attachmentsInfo = "Sent with the report: game logs, your save files, system specification (OS, CPU, GPU, RAM), game version and your Steam name.";
        public string privacy = "Privacy policy";
        public string send = "Send report";
        public string cancel = "Cancel";
        public string close = "Close";
        public string preparing = "Preparing the report…";
        public string sending = "Sending… {0}%";
        public string sent = "Thank you! Report {0} has been sent.";
        public string failed = "The report could not be sent: {0}";
        public string errorTitle = "Please enter a title.";
        public string errorDescription = "Please describe the problem.";
        public string errorEmail = "This e-mail address does not look right.";
        public string errorNetwork = "no connection to the server";
        public string errorTooMany = "too many reports in a short time, try again later";
        public string errorTooLarge = "the report is too large";
        public string errorServer = "server error ({0})";
        public string errorNotConfigured = "the bug reporter is not configured";

        /// <summary>Text for a key (field name), passed through BugReporter.Localize when set.</summary>
        public string Get(string key)
        {
            var field = typeof(BugReportTexts).GetField(key);
            string def = field != null ? (string)field.GetValue(this) : key;
            var loc = BugReporter.Localize;
            if (loc == null) return def;
            try
            {
                string t = loc(key, def);
                return string.IsNullOrEmpty(t) ? def : t;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return def;
            }
        }

        public string Format(string key, params object[] args)
        {
            try { return string.Format(Get(key), args); }
            catch (FormatException) { return Get(key); }
        }
    }
}
