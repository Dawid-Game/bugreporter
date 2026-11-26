using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RubensGames.BugReporting.Editor
{
    /// <summary>
    /// Tools ▸ Rubens Bug Reporter ▸ Bug Reports — the reports from the board: read them, download their files,
    /// and start the game in the editor on the saves from a report.
    /// </summary>
    public class BugReportsWindow : EditorWindow
    {
        sealed class Item
        {
            public string id, title, column, created;
            public Dictionary<string, object> report;
            public string Game => MiniJson.Str(MiniJson.Obj(report, "game"), "version");
            public string Player => MiniJson.Str(MiniJson.Obj(report, "player"), "name");
            public string ReportId => MiniJson.Str(report, "id");
        }

        static readonly string[] ColumnIds = { "", "planned", "progress", "testing", "done" };
        static readonly string[] ColumnNames = { "Wszystkie", "Planned", "In progress", "Testing", "Completed" };

        List<Item> _items = new List<Item>();
        string _boardName = "";
        string _selected = "";
        string _search = "";
        int _column;
        string _status = "";
        bool _busy;
        Vector2 _listScroll, _detailScroll;
        Texture2D _shot;
        string _shotFor = "";

        [MenuItem("Tools/Rubens Bug Reporter/Bug Reports", priority = 11)]
        public static void Open()
        {
            var w = GetWindow<BugReportsWindow>("Bug Reports");
            w.minSize = new Vector2(760, 420);
        }

        void OnEnable()
        {
            Refresh();
        }

        void OnDisable()
        {
            if (_shot != null) DestroyImmediate(_shot);
        }

        void Say(string text)
        {
            _status = text ?? "";
            Repaint();
        }

        async void Refresh()
        {
            var settings = BugReporterSettings.Instance;
            if (settings == null || !settings.IsConfigured || _busy) return;
            _busy = true;
            Say("Pobieram listę zgłoszeń…");
            var r = await BugReporterServer.Call(settings.ServerUrl, "action=list&board=" + Uri.EscapeDataString(settings.boardId));
            _busy = false;
            if (!r.Ok)
            {
                Say(BugReporterServer.Explain(r));
                return;
            }
            _boardName = MiniJson.Str(r.Json, "name");
            _items = (MiniJson.Arr(r.Json, "reports") ?? new List<object>()).Select(o => new Item
            {
                id = MiniJson.Str(o, "id"),
                title = MiniJson.Str(o, "title"),
                column = MiniJson.Str(o, "column"),
                created = MiniJson.Str(o, "created"),
                report = MiniJson.Obj(o, "report") ?? new Dictionary<string, object>(),
            }).OrderByDescending(i => i.created).ToList();
            Say("Zgłoszeń: " + _items.Count);
        }

        void OnGUI()
        {
            var settings = BugReporterSettings.Instance;
            if (settings == null || !settings.IsConfigured)
            {
                EditorGUILayout.HelpBox("Projekt nie jest jeszcze podłączony do boarda ze zgłoszeniami.", MessageType.Info);
                if (GUILayout.Button("Otwórz Setup")) BugReporterSetupWindow.Open();
                return;
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(string.IsNullOrEmpty(_boardName) ? settings.boardName : _boardName, EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(_busy))
                {
                    if (GUILayout.Button("Odśwież", EditorStyles.toolbarButton, GUILayout.Width(70))) Refresh();
                }
                _column = EditorGUILayout.Popup(_column, ColumnNames, EditorStyles.toolbarPopup, GUILayout.Width(110));
                _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(120));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Board w przeglądarce", EditorStyles.toolbarButton))
                    Application.OpenURL(settings.ServerUrl + "/tasks/?board=" + Uri.EscapeDataString(settings.boardId));
                if (GUILayout.Button("Setup", EditorStyles.toolbarButton)) BugReporterSetupWindow.Open();
            }

            if (BugReplayTools.SavesSwapped)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    string task = BugReplayTools.ActiveTask();
                    GUILayout.Label("⚠ Lokalne save'y są podmienione na save ze zgłoszenia " + (task.Length > 0 ? task : "?") +
                                    ". Twoje własne czekają w kopii.", EditorStyles.wordWrappedLabel);
                    using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    {
                        if (GUILayout.Button("Przywróć moje save'y", GUILayout.Width(160))) Restore(settings);
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                DrawList();
                DrawDetail(settings);
            }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(_status, EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                BugReplayTools.AutoRestore = GUILayout.Toggle(BugReplayTools.AutoRestore,
                    new GUIContent("Przywracaj moje save'y po wyjściu z Play", "Po zatrzymaniu gry save'y ze zgłoszenia są usuwane, a Twoje wracają na miejsce."),
                    EditorStyles.toolbarButton);
            }
        }

        IEnumerable<Item> Filtered()
        {
            string col = ColumnIds[Mathf.Clamp(_column, 0, ColumnIds.Length - 1)];
            string q = _search.Trim();
            foreach (var i in _items)
            {
                if (col.Length > 0 && i.column != col) continue;
                if (q.Length > 0 && (i.id + " " + i.title + " " + i.Player + " " + i.Game).IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                yield return i;
            }
        }

        void DrawList()
        {
            using (var scroll = new EditorGUILayout.ScrollViewScope(_listScroll, GUILayout.Width(Mathf.Clamp(position.width * 0.4f, 280, 460))))
            {
                _listScroll = scroll.scrollPosition;
                var rowStyle = new GUIStyle(EditorStyles.label) { richText = true, wordWrap = false, fixedHeight = 36, padding = new RectOffset(6, 6, 3, 3) };
                foreach (var i in Filtered())
                {
                    Rect rect = GUILayoutUtility.GetRect(GUIContent.none, rowStyle, GUILayout.ExpandWidth(true));
                    if (i.id == _selected) EditorGUI.DrawRect(rect, new Color(0.24f, 0.49f, 0.9f, 0.35f));
                    string meta = string.Join(" · ", new[] { ShortDate(i.created), i.Game.Length > 0 ? "v" + i.Game.TrimStart('v') : "", i.Player, ColumnLabel(i.column) }
                        .Where(s => !string.IsNullOrEmpty(s)));
                    GUI.Label(rect, "<b>" + i.id + "</b>  " + Escape(i.title) + "\n<size=10><color=#909090>" + Escape(meta) + "</color></size>", rowStyle);
                    if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition))
                    {
                        Select(i);
                        Event.current.Use();
                    }
                }
                if (_items.Count == 0 && !_busy) GUILayout.Label("Brak zgłoszeń na tym boardzie.", EditorStyles.centeredGreyMiniLabel);
            }
        }

        static string Escape(string s) => (s ?? "").Replace("<", "‹").Replace(">", "›");

        static string ShortDate(string iso)
        {
            return DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var d)
                ? d.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                : iso;
        }

        static string ColumnLabel(string id)
        {
            int i = Array.IndexOf(ColumnIds, id);
            return i > 0 ? ColumnNames[i] : id;
        }

        void Select(Item item)
        {
            _selected = item.id;
            _detailScroll = Vector2.zero;
            LoadScreenshot(item);
            Repaint();
        }

        async void LoadScreenshot(Item item)
        {
            if (_shotFor == item.id) return;
            _shotFor = item.id;
            if (_shot != null) DestroyImmediate(_shot);
            _shot = null;
            var settings = BugReporterSettings.Instance;
            var files = MiniJson.Arr(item.report, "files") ?? new List<object>();
            string name = files.Where(f => MiniJson.Str(f, "kind") == "screenshot").Select(f => MiniJson.Str(f, "name")).FirstOrDefault();
            if (string.IsNullOrEmpty(name) || settings == null) return;

            string local = Path.Combine(BugReplayTools.ReportFolder(settings.boardId, item.id), name);
            byte[] data = File.Exists(local) ? File.ReadAllBytes(local) : await BugReporterServer.Download(settings.ServerUrl, settings.boardId, item.ReportId, name);
            if (data == null || _shotFor != item.id) return;
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            if (tex.LoadImage(data)) _shot = tex;
            else DestroyImmediate(tex);
            Repaint();
        }

        void DrawDetail(BugReporterSettings settings)
        {
            using (var scroll = new EditorGUILayout.ScrollViewScope(_detailScroll))
            {
                _detailScroll = scroll.scrollPosition;
                var item = _items.FirstOrDefault(i => i.id == _selected);
                if (item == null)
                {
                    GUILayout.Label("Wybierz zgłoszenie z listy.", EditorStyles.centeredGreyMiniLabel);
                    return;
                }
                var r = item.report;
                var wrap = new GUIStyle(EditorStyles.label) { wordWrap = true, richText = false };

                EditorGUILayout.LabelField(item.id + " — " + item.title, new GUIStyle(EditorStyles.boldLabel) { wordWrap = true, fontSize = 14 });
                if (MiniJson.Bool(r, "missing"))
                {
                    EditorGUILayout.HelpBox("Plików tego zgłoszenia nie ma już na serwerze.", MessageType.Warning);
                    return;
                }

                bool hasSaves = (MiniJson.Arr(r, "files") ?? new List<object>()).Any(f => MiniJson.Str(f, "name") == "saves.zip");
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(_busy || !hasSaves || EditorApplication.isPlayingOrWillChangePlaymode))
                    {
                        if (GUILayout.Button(new GUIContent("▶ Graj na tym save", "Pobiera zgłoszenie, odkłada Twoje save'y do kopii, wgrywa save'y gracza i uruchamia grę."), GUILayout.Height(28)))
                            Play(settings, item, true);
                        if (GUILayout.Button(new GUIContent("Wgraj save (bez Play)", "Jak wyżej, ale bez uruchamiania gry."), GUILayout.Height(28)))
                            Play(settings, item, false);
                    }
                    using (new EditorGUI.DisabledScope(_busy))
                    {
                        if (GUILayout.Button(new GUIContent("Pobierz pliki", "Zapisuje wszystkie pliki zgłoszenia w Library/RubensBugReports i otwiera folder."), GUILayout.Height(28)))
                            Download(settings, item, true);
                    }
                    if (GUILayout.Button("Task ↗", GUILayout.Height(28), GUILayout.Width(60)))
                        Application.OpenURL(settings.ServerUrl + "/tasks/?board=" + Uri.EscapeDataString(settings.boardId) + "&task=" + Uri.EscapeDataString(item.id));
                }
                if (!hasSaves) EditorGUILayout.HelpBox("To zgłoszenie przyszło bez save'ów.", MessageType.None);

                var game = MiniJson.Obj(r, "game");
                var player = MiniJson.Obj(r, "player");
                var sys = MiniJson.Obj(r, "system");
                var session = MiniJson.Obj(r, "session");
                var saves = MiniJson.Obj(r, "saves");

                EditorGUILayout.Space();
                using (Box("Opis gracza", new Color(0.94f, 0.27f, 0.27f)))
                {
                    string description = MiniJson.Str(r, "description");
                    EditorGUILayout.LabelField(description.Length > 0 ? description : "(bez opisu)", wrap);
                }

                string nick = MiniJson.Str(player, "name"), mail = MiniJson.Str(r, "email");
                if (nick.Length > 0 || mail.Length > 0 || MiniJson.Str(player, "profileUrl").Length > 0)
                {
                    using (Box("Gracz", new Color(0.23f, 0.51f, 0.96f)))
                    {
                        Row("Nick", nick.Length > 0 ? nick : "?", MiniJson.Str(player, "profileUrl"), "Profil Steam ↗");
                        Row("E-mail", mail, mail.Length > 0 ? "mailto:" + mail : null, "Napisz ↗");
                    }
                }

                using (Box("Gra i sesja", new Color(0.55f, 0.36f, 0.96f)))
                {
                    string build = MiniJson.Bool(game, "editor") ? "z edytora" : MiniJson.Bool(game, "devBuild") ? "development build" : "";
                    Row("Gra", Join(MiniJson.Str(game, "name") + " " + MiniJson.Str(game, "version"), MiniJson.Str(game, "platform"), build));
                    Row("Scena", MiniJson.Str(session, "scene"));
                    Row("Czas gry", TimeSpan.FromSeconds(MiniJson.Num(session, "playTime")).ToString(@"hh\:mm\:ss"));
                    Row("Bieżący save", MiniJson.Str(saves, "current"));
                    var custom = MiniJson.Obj(r, "custom");
                    if (custom != null) foreach (var kv in custom) Row(kv.Key, Convert.ToString(kv.Value));
                    Row("Czas u gracza", MiniJson.Str(session, "timeLocal"));
                    Row("Odebrano", ShortDate(MiniJson.Str(r, "received")));
                    Row("Silnik", "Unity " + MiniJson.Str(game, "unity"));
                }

                using (Box("Sprzęt", new Color(0.08f, 0.72f, 0.65f)))
                {
                    Row("System", MiniJson.Str(sys, "os"));
                    Row("Procesor", Join(MiniJson.Str(sys, "cpu"), MiniJson.Num(sys, "cpuCores") > 0 ? MiniJson.Num(sys, "cpuCores") + " wątków" : ""));
                    Row("Pamięć", MiniJson.Num(sys, "ramMb") > 0 ? Math.Round(MiniJson.Num(sys, "ramMb") / 1024.0) + " GB RAM" : "");
                    Row("Karta graf.", Join(MiniJson.Str(sys, "gpu"), MiniJson.Num(sys, "vramMb") > 0 ? Math.Round(MiniJson.Num(sys, "vramMb") / 1024.0, 1) + " GB" : "",
                        MiniJson.Str(sys, "graphicsApi")));
                    Row("Ekran", Join(MiniJson.Str(sys, "resolution"), MiniJson.Str(sys, "fullscreen"),
                        MiniJson.Str(sys, "quality").Length > 0 ? "jakość: " + MiniJson.Str(sys, "quality") : ""));
                }

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Pliki", EditorStyles.boldLabel);
                foreach (var f in MiniJson.Arr(r, "files") ?? new List<object>())
                {
                    EditorGUILayout.LabelField("• " + MiniJson.Str(f, "name"), EditorUtility.FormatBytes(MiniJson.Num(f, "size")));
                }
                var savedFiles = MiniJson.Arr(saves, "files");
                if (savedFiles != null && savedFiles.Count > 0)
                {
                    EditorGUILayout.LabelField("Save'y w zgłoszeniu (" + savedFiles.Count + ")", EditorStyles.boldLabel);
                    string current = MiniJson.Str(saves, "current");
                    foreach (var f in savedFiles.Take(40))
                    {
                        string path = MiniJson.Str(f, "path");
                        EditorGUILayout.LabelField((path == current ? "★ " : "• ") + path, EditorUtility.FormatBytes(MiniJson.Num(f, "size")));
                    }
                }

                if (_shot != null && _shotFor == item.id)
                {
                    EditorGUILayout.Space();
                    float w = Mathf.Min(EditorGUIUtility.currentViewWidth - 40, position.width * 0.6f - 30);
                    Rect rect = GUILayoutUtility.GetRect(w, w * _shot.height / Mathf.Max(1, _shot.width), GUILayout.ExpandWidth(false));
                    GUI.DrawTexture(rect, _shot, ScaleMode.ScaleToFit);
                }
            }
        }

        static string Join(params string[] parts)
        {
            return string.Join(" · ", parts.Select(p => (p ?? "").Trim()).Where(p => p.Length > 0));
        }

        // A framed group with a coloured title, closed by Dispose (use with "using").
        static IDisposable Box(string title, Color color)
        {
            var scope = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            var style = new GUIStyle(EditorStyles.miniBoldLabel);
            style.normal.textColor = EditorGUIUtility.isProSkin ? Color.Lerp(color, Color.white, 0.35f) : Color.Lerp(color, Color.black, 0.25f);
            Rect rect = GUILayoutUtility.GetRect(new GUIContent(title.ToUpperInvariant()), style);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + 2, 3, rect.height - 4), color);
            GUI.Label(new Rect(rect.x + 8, rect.y, rect.width - 8, rect.height), title.ToUpperInvariant(), style);
            return scope;
        }

        static void Row(string label, string value, string url = null, string urlLabel = "Otwórz ↗")
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label, EditorStyles.miniLabel, GUILayout.Width(86));
                EditorGUILayout.SelectableLabel(value, EditorStyles.wordWrappedLabel, GUILayout.Height(EditorGUIUtility.singleLineHeight));
                if (!string.IsNullOrEmpty(url) && GUILayout.Button(urlLabel, EditorStyles.miniButton, GUILayout.Width(100))) Application.OpenURL(url);
            }
        }

        async void Download(BugReporterSettings settings, Item item, bool reveal)
        {
            _busy = true;
            string folder = await BugReplayTools.DownloadAsync(settings.ServerUrl, settings.boardId, item.id, item.report, Say);
            _busy = false;
            if (folder != null && reveal) EditorUtility.RevealInFinder(Path.Combine(folder, "report.json"));
            Repaint();
        }

        async void Play(BugReporterSettings settings, Item item, bool enterPlayMode)
        {
            if (!BugReplayTools.SavesSwapped && !EditorUtility.DisplayDialog("Granie na save ze zgłoszenia " + item.id,
                    "Twoje lokalne save'y tej gry zostaną odłożone do kopii (Library/RubensBugReports), a na ich miejsce trafią save'y gracza.\n\n" +
                    "Wrócisz do swoich przyciskiem „Przywróć moje save'y” w tym oknie.", "Podmień save'y", "Anuluj"))
            {
                return;
            }
            _busy = true;
            try
            {
                string folder = await BugReplayTools.DownloadAsync(settings.ServerUrl, settings.boardId, item.id, item.report, Say);
                if (folder == null) return;
                int n = BugReplayTools.InstallSaves(settings, folder, settings.boardId, item.id, item.report);
                Say("Wgrano " + n + " plików save ze zgłoszenia " + item.id + ".");
                if (enterPlayMode) EditorApplication.isPlaying = true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Say("Nie udało się wgrać save'ów: " + e.Message);
            }
            finally
            {
                _busy = false;
                Repaint();
            }
        }

        void Restore(BugReporterSettings settings)
        {
            try
            {
                BugReplayTools.RestoreSaves(settings);
                Say("Przywrócono Twoje save'y.");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Say("Nie udało się przywrócić save'ów: " + e.Message);
            }
        }
    }
}
