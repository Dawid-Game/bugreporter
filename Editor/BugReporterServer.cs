using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;

namespace RubensGames.BugReporting.Editor
{
    /// <summary>Answer of the bug report API.</summary>
    public sealed class BugServerResponse
    {
        public int Code;
        public Dictionary<string, object> Json;
        public string Error = "";
        public bool Ok => Code >= 200 && Code < 300 && Json != null;
    }

    /// <summary>
    /// Editor-side client of /bugs/api.php. The developer token (from logging in with the dashboard account,
    /// or a pasted agent key) is kept in EditorPrefs on this machine — never in the project.
    /// </summary>
    public static class BugReporterServer
    {
        static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };

        static string Key(string server, string what)
        {
            return "RubensBugReporter." + what + "." + (server ?? "").TrimEnd('/').ToLowerInvariant();
        }

        public static string Token(string server) => EditorPrefs.GetString(Key(server, "token"), "");
        public static string User(string server) => EditorPrefs.GetString(Key(server, "user"), "");

        public static void SetToken(string server, string token, string user)
        {
            EditorPrefs.SetString(Key(server, "token"), token ?? "");
            EditorPrefs.SetString(Key(server, "user"), user ?? "");
        }

        static HttpRequestMessage Request(string server, HttpMethod method, string query)
        {
            var req = new HttpRequestMessage(method, server.TrimEnd('/') + "/bugs/" + query);
            string token = Token(server);
            if (token.Length > 0)
            {
                req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
                req.Headers.TryAddWithoutValidation("X-Organizer-Token", token);
            }
            return req;
        }

        /// <summary>GET (body == null) or POST with a JSON body. Never throws.</summary>
        public static async Task<BugServerResponse> Call(string server, string query, object body = null)
        {
            var result = new BugServerResponse();
            try
            {
                using (var req = Request(server, body == null ? HttpMethod.Get : HttpMethod.Post, "api.php?" + query))
                {
                    if (body != null) req.Content = new StringContent(MiniJson.Serialize(body), Encoding.UTF8, "application/json");
                    using (var res = await Http.SendAsync(req))
                    {
                        result.Code = (int)res.StatusCode;
                        string text = await res.Content.ReadAsStringAsync();
                        result.Json = MiniJson.Obj(MiniJson.Deserialize(text));
                        if (!result.Ok)
                        {
                            string err = MiniJson.Str(result.Json, "error");
                            result.Error = err.Length > 0 ? err : "HTTP " + result.Code;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                result.Error = e.InnerException != null ? e.InnerException.Message : e.Message;
            }
            return result;
        }

        /// <summary>Downloads one file of a report. Returns null on failure.</summary>
        public static async Task<byte[]> Download(string server, string board, string report, string name)
        {
            try
            {
                string path = "files/" + Uri.EscapeDataString(board) + "/" + Uri.EscapeDataString(report) + "/" + Uri.EscapeDataString(name);
                using (var req = Request(server, HttpMethod.Get, path))
                using (var res = await Http.SendAsync(req))
                {
                    if (!res.IsSuccessStatusCode) return null;
                    return await res.Content.ReadAsByteArrayAsync();
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Human-readable (Polish) explanation of an API error.</summary>
        public static string Explain(BugServerResponse r)
        {
            if (r.Code == 401) return "Brak dostępu — zaloguj się (Tools ▸ Rubens Bug Reporter ▸ Setup).";
            if (r.Code == 404) return "Serwer nie zna tego adresu albo boarda (404). Sprawdź adres serwera i czy bug tracker jest wdrożony.";
            if (r.Code == 429) return "Za dużo prób w krótkim czasie. Spróbuj za kilka minut.";
            if (r.Code == 0) return "Brak połączenia z serwerem: " + r.Error;
            return "Błąd serwera: " + r.Error + " (HTTP " + r.Code + ")";
        }
    }
}
