using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RubensGames.BugReporting.Editor
{
    /// <summary>Tools ▸ Rubens Bug Reporter ▸ Setup — connects the project to a bug board on the studio server.</summary>
    public class BugReporterSetupWindow : EditorWindow
    {
        const string AssetPath = "Assets/Resources/" + BugReporterSettings.ResourceName + ".asset";
        const string DefaultServer = "https://rubensgames.dev";

        string _server = DefaultServer;
        string _boardName = "";
        string _username = "";
        // never written anywhere: not to the window layout, not to the project — only sent to the server when logging in
        [NonSerialized] string _password = "";
        [NonSerialized] string _pastedKey = "";
        string _message = "";
        MessageType _messageType = MessageType.Info;
        bool _busy;
        Vector2 _scroll;
        UnityEditor.Editor _settingsEditor;

        [MenuItem("Tools/Rubens Bug Reporter/Setup", priority = 10)]
        public static void Open()
        {
            var w = GetWindow<BugReporterSetupWindow>("Bug Reporter — Setup");
            w.minSize = new Vector2(460, 520);
        }

        public static BugReporterSettings FindSettings()
        {
            var s = AssetDatabase.LoadAssetAtPath<BugReporterSettings>(AssetPath);
            if (s != null) return s;
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(BugReporterSettings)))
            {
                s = AssetDatabase.LoadAssetAtPath<BugReporterSettings>(AssetDatabase.GUIDToAssetPath(guid));
                if (s != null) return s;
            }
            return null;
        }

        static BugReporterSettings CreateSettings()
        {
            Directory.CreateDirectory("Assets/Resources");
            var s = CreateInstance<BugReporterSettings>();
            AssetDatabase.CreateAsset(s, AssetPath);
            AssetDatabase.SaveAssets();
            return s;
        }

        void OnEnable()
        {
            var s = FindSettings();
            if (s != null)
            {
                _server = string.IsNullOrEmpty(s.serverUrl) ? DefaultServer : s.serverUrl;
                _boardName = s.boardName;
            }
            if (string.IsNullOrEmpty(_boardName)) _boardName = (Application.productName + " BUG REPORT").ToUpperInvariant();
        }

        void OnDisable()
        {
            if (_settingsEditor != null) DestroyImmediate(_settingsEditor);
        }

        void Say(string text, MessageType type = MessageType.Info)
        {
            _message = text;
            _messageType = type;
            Repaint();
        }

        void OnGUI()
        {
            var settings = FindSettings();
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.Space();

            EditorGUILayout.LabelField("1. Serwer i logowanie", EditorStyles.boldLabel);
            _server = EditorGUILayout.TextField(new GUIContent("Adres serwera", "Np. https://rubensgames.dev albo http://localhost:8080 do testów lokalnych"), _server).Trim();
            string user = BugReporterServer.User(_server);
            if (BugReporterServer.Token(_server).Length > 0)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Zalogowano", string.IsNullOrEmpty(user) ? "(klucz)" : user);
                    if (GUILayout.Button("Wyloguj", GUILayout.Width(80))) BugReporterServer.SetToken(_server, "", "");
                }
            }
            else
            {
                EditorGUILayout.HelpBox("Zaloguj się kontem z panelu (rubensgames.dev/dashboard) albo wklej klucz agenta. " +
                                        "Dane logowania zostają tylko na tym komputerze (EditorPrefs), nie trafiają do projektu.", MessageType.None);
                _username = EditorGUILayout.TextField("Login", _username);
                _password = EditorGUILayout.PasswordField("Hasło", _password);
                using (new EditorGUI.DisabledScope(_busy || _username.Length == 0 || _password.Length == 0))
                {
                    if (GUILayout.Button("Zaloguj")) Login();
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    _pastedKey = EditorGUILayout.PasswordField(new GUIContent("…albo klucz", "Klucz agenta z config.php (api_keys)"), _pastedKey);
                    using (new EditorGUI.DisabledScope(_busy || _pastedKey.Length == 0))
                    {
                        if (GUILayout.Button("Użyj", GUILayout.Width(60))) UseKey();
                    }
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("2. Board na zgłoszenia", EditorStyles.boldLabel);
            _boardName = EditorGUILayout.TextField(new GUIContent("Nazwa boarda", "Projekt w Taskach Organizera, do którego wpadają zgłoszenia. Zostanie założony, jeśli go nie ma."), _boardName);
            using (new EditorGUI.DisabledScope(_busy || _boardName.Trim().Length == 0))
            {
                if (GUILayout.Button(settings != null && settings.IsConfigured ? "Podłącz ponownie / zmień board" : "Utwórz / podłącz board")) Connect(false);
            }
            if (settings != null && settings.IsConfigured)
            {
                EditorGUILayout.HelpBox("Podłączono: „" + settings.boardName + "” (id: " + settings.boardId + ") na " + settings.ServerUrl, MessageType.Info);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Otwórz board w przeglądarce")) Application.OpenURL(settings.ServerUrl + "/tasks/?board=" + Uri.EscapeDataString(settings.boardId));
                    using (new EditorGUI.DisabledScope(_busy))
                    {
                        if (GUILayout.Button("Wyślij testowe zgłoszenie")) SendTest(settings);
                    }
                }
            }

            if (_message.Length > 0) EditorGUILayout.HelpBox(_message, _messageType);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("3. Agenci AI", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Skille opisują agentom (Claude Code itd.), jak podpiąć reporter pod save'y gry, jak zmienić wygląd okienka " +
                                    "i jak odtwarzać zgłoszenia. Trafiają do .claude/skills w projekcie.", MessageType.None);
            if (GUILayout.Button("Zainstaluj / odśwież skille agentów")) Say(AgentSkillsInstaller.Install());

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("4. Ustawienia", EditorStyles.boldLabel);
            if (settings == null)
            {
                EditorGUILayout.HelpBox("Plik ustawień powstanie po podłączeniu boarda (" + AssetPath + ").", MessageType.None);
            }
            else
            {
                if (_settingsEditor == null || _settingsEditor.target != settings)
                {
                    if (_settingsEditor != null) DestroyImmediate(_settingsEditor);
                    _settingsEditor = UnityEditor.Editor.CreateEditor(settings);
                }
                _settingsEditor.OnInspectorGUI();
            }
            EditorGUILayout.EndScrollView();
        }

        async void Login()
        {
            _busy = true;
            Say("Loguję…");
            var r = await BugReporterServer.Call(_server, "action=login", new Dictionary<string, object> { ["username"] = _username.Trim(), ["password"] = _password });
            _busy = false;
            if (r.Ok)
            {
                BugReporterServer.SetToken(_server, MiniJson.Str(r.Json, "token"), MiniJson.Str(r.Json, "user"));
                _password = "";
                Say("Zalogowano jako " + MiniJson.Str(r.Json, "user") + ".");
            }
            else Say(r.Code == 401 ? "Zły login albo hasło." : BugReporterServer.Explain(r), MessageType.Error);
        }

        async void UseKey()
        {
            _busy = true;
            BugReporterServer.SetToken(_server, _pastedKey.Trim(), "");
            var r = await BugReporterServer.Call(_server, "action=me");
            _busy = false;
            if (r.Ok)
            {
                BugReporterServer.SetToken(_server, _pastedKey.Trim(), MiniJson.Str(r.Json, "me"));
                _pastedKey = "";
                Say("Klucz działa.");
            }
            else
            {
                BugReporterServer.SetToken(_server, "", "");
                Say(r.Code == 401 ? "Serwer nie zna tego klucza." : BugReporterServer.Explain(r), MessageType.Error);
            }
        }

        async void Connect(bool adopt)
        {
            _busy = true;
            Say("Łączę z serwerem…");
            var body = new Dictionary<string, object> { ["name"] = _boardName.Trim() };
            if (adopt) body["adopt"] = true;
            var r = await BugReporterServer.Call(_server, "action=setup", body);
            _busy = false;

            if (r.Code == 409 && !adopt)
            {
                string board = MiniJson.Str(r.Json, "board");
                if (EditorUtility.DisplayDialog("Projekt już istnieje",
                        "W Taskach jest już zwykły projekt „" + board + "”, który nie jest boardem na zgłoszenia.\n\n" +
                        "Podpiąć go mimo to? Zgłoszenia graczy będą wpadać między jego taski.", "Podepnij", "Anuluj"))
                {
                    Connect(true);
                }
                else Say("Wybierz inną nazwę boarda.", MessageType.Warning);
                return;
            }
            if (!r.Ok)
            {
                Say(BugReporterServer.Explain(r), MessageType.Error);
                return;
            }

            var settings = FindSettings() ?? CreateSettings();
            Undo.RecordObject(settings, "Bug Reporter setup");
            settings.serverUrl = _server.TrimEnd('/');
            settings.boardName = MiniJson.Str(r.Json, "name");
            settings.boardId = MiniJson.Str(r.Json, "board");
            settings.submitKey = MiniJson.Str(r.Json, "key");
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            _boardName = settings.boardName;
            Say((MiniJson.Bool(r.Json, "created") ? "Założono board „" : "Podłączono board „") + settings.boardName + "”. " +
                "W grze okno zgłoszenia otwiera " + settings.hotkey + " albo BugReporter.Open().");
        }

        async void SendTest(BugReporterSettings settings)
        {
            _busy = true;
            Say("Wysyłam testowe zgłoszenie…");
            var draft = new BugReportDraft
            {
                Title = "Test z edytora (" + Environment.UserName + ")",
                Description = "Zgłoszenie testowe wysłane z okna Setup. Można usunąć.",
                IncludeScreenshot = false,
            };
            BugReportResult result;
            try
            {
                result = await BugReportSender.SendAsync(draft, settings);
            }
            catch (Exception e)
            {
                result = new BugReportResult { Error = e.Message };
            }
            _busy = false;
            if (result.Success) Say("Wysłano — na boardzie jest task " + result.Id + ".");
            else Say("Nie udało się: " + result.Error + " (HTTP " + result.HttpCode + ")", MessageType.Error);
        }
    }
}
