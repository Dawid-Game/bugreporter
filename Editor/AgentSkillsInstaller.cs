using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RubensGames.BugReporting.Editor
{
    /// <summary>
    /// Copies the agent skills shipped with the package (AgentSkills~) into the project's .claude/skills,
    /// where coding agents look for them.
    /// </summary>
    public static class AgentSkillsInstaller
    {
        [MenuItem("Tools/Rubens Bug Reporter/Install Agent Skills", priority = 30)]
        static void InstallMenu()
        {
            EditorUtility.DisplayDialog("Rubens Bug Reporter", Install(), "OK");
        }

        public static string Install()
        {
            try
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(AgentSkillsInstaller).Assembly);
                string source = package != null
                    ? Path.Combine(package.resolvedPath, "AgentSkills~")
                    : Path.Combine(Application.dataPath, "RubensBugReporter", "AgentSkills~");
                if (!Directory.Exists(source)) return "Nie znaleziono folderu ze skillami: " + source;

                string project = Path.GetDirectoryName(Application.dataPath);
                string target = Path.Combine(project, ".claude", "skills");
                int count = 0;
                foreach (string dir in Directory.GetDirectories(source))
                {
                    string dest = Path.Combine(target, Path.GetFileName(dir));
                    if (Directory.Exists(dest)) Directory.Delete(dest, true);
                    CopyTree(dir, dest);
                    count++;
                }
                return "Zainstalowano skille (" + count + ") w " + target;
            }
            catch (Exception e)
            {
                return "Nie udało się zainstalować skilli: " + e.Message;
            }
        }

        static void CopyTree(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from))
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
            }
            foreach (string dir in Directory.GetDirectories(from)) CopyTree(dir, Path.Combine(to, Path.GetFileName(dir)));
        }
    }
}
