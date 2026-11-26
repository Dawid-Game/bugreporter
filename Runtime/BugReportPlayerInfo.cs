using System;
using System.Reflection;

namespace RubensGames.BugReporting
{
    /// <summary>
    /// Who is playing. Set it explicitly with <see cref="BugReporter.SetPlayer"/>, or leave it to auto-detection:
    /// Steamworks.NET and Facepunch.Steamworks are found by reflection, so the package does not depend on either.
    /// </summary>
    public static class BugReportPlayerInfo
    {
        internal static string OverrideName;
        internal static string OverrideSteamId;

        public static void Resolve(out string name, out string steamId)
        {
            name = OverrideName ?? "";
            steamId = OverrideSteamId ?? "";
            if (name.Length > 0 && steamId.Length > 0) return;

            string autoName = "", autoId = "";
            try
            {
                if (!TrySteamworksNet(ref autoName, ref autoId)) TryFacepunch(ref autoName, ref autoId);
            }
            catch (Exception)
            {
                // Steam not running / not initialised — the report goes without the player
            }
            if (name.Length == 0) name = autoName;
            if (steamId.Length == 0) steamId = autoId;
        }

        // Assemblies the two Steam wrappers ship as (package, .dll plugin, or sources dropped into Assets).
        static readonly string[] SteamAssemblies =
        {
            "com.rlabrecque.steamworks.net", "Steamworks.NET",
            "Facepunch.Steamworks.Win64", "Facepunch.Steamworks.Win32", "Facepunch.Steamworks.Posix", "Facepunch.Steamworks",
            "Assembly-CSharp-firstpass", "Assembly-CSharp",
        };

        static Type FindType(string fullName)
        {
            foreach (string asm in SteamAssemblies)
            {
                var t = Type.GetType(fullName + ", " + asm, false);
                if (t != null) return t;
            }
            return null;
        }

        // Steamworks.NET: SteamFriends.GetPersonaName(), SteamUser.GetSteamID().m_SteamID
        static bool TrySteamworksNet(ref string name, ref string id)
        {
            var friends = FindType("Steamworks.SteamFriends");
            var user = FindType("Steamworks.SteamUser");
            if (friends == null || user == null) return false;
            var getName = friends.GetMethod("GetPersonaName", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            var getId = user.GetMethod("GetSteamID", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (getName == null || getId == null) return false;
            try
            {
                name = getName.Invoke(null, null) as string ?? "";
                object steamId = getId.Invoke(null, null);
                var field = steamId?.GetType().GetField("m_SteamID");
                if (field != null) id = Convert.ToUInt64(field.GetValue(steamId)).ToString();
                if (id == "0") id = "";
            }
            catch (Exception)
            {
                name = "";
                id = "";
            }
            return true;
        }

        // Facepunch.Steamworks: SteamClient.IsValid, SteamClient.Name, SteamClient.SteamId.Value
        static void TryFacepunch(ref string name, ref string id)
        {
            var client = FindType("Steamworks.SteamClient");
            if (client == null) return;
            var valid = client.GetProperty("IsValid", BindingFlags.Public | BindingFlags.Static);
            if (valid == null || !(valid.GetValue(null) is bool ok) || !ok) return;
            name = client.GetProperty("Name", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string ?? "";
            object steamId = client.GetProperty("SteamId", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            var value = steamId?.GetType().GetField("Value");
            if (value != null) id = Convert.ToUInt64(value.GetValue(steamId)).ToString();
        }
    }
}
