---
name: bug-reporter-triage
description: Reads player bug reports collected by Rubens Bug Reporter (task, logs, crash dumps, save files, system specification) and reproduces them in the Unity editor on the player's save. Use when asked to look at, analyse, reproduce or fix a reported bug such as BUG-12, or to summarise incoming bug reports.
---

# Working with player bug reports

Every report is a task on the game's bug board in the studio Organizer (project id = `boardId` in `Assets/Resources/RubensBugReporterSettings.asset`) plus a folder of files on the server.

## Where the data is

**Downloaded copy (preferred).** When a developer pressed *Pobierz pliki* or *Graj na tym save* in `Tools ▸ Rubens Bug Reporter ▸ Bug Reports`, the report is in the project:

```
Library/RubensBugReports/<boardId>/<TASK-ID>/
  report.json          everything the game collected (see below)
  screenshot.jpg       what the player saw when opening the report window
  Player.log.txt       log of the session with the bug (end of the file if it was long)
  Player-prev.log.txt  log of the previous session — the one that matters after a crash
  saves.zip, saves/    the player's save files (root0/… = first save root in the settings)
  crashes.zip, crashes/  Unity crash folders (error.log, crash.dmp, Player.log)
```

If the folder is missing, ask the developer to download the report from that window, or fetch it from the server.

**Server.** With the `organizer` MCP server: `tasks_list` with `project = <boardId>` lists the reports, and with `id` returns one task (player text, summary, attachment URLs). The raw API, with a key from the developer (`Authorization: Bearer <key>`):

- `GET <server>/bugs/api.php?action=list&board=<boardId>` — all reports with their `report.json`
- `GET <server>/bugs/files/<boardId>/<reportId>/<file>` — one file (`reportId` is `report.id`, shown in the task as “Zgłoszenie: …”)

Never print or commit keys, and never paste a player's e-mail or Steam profile into code, commits or public channels.

## report.json

| field | content |
|---|---|
| `title`, `description`, `email` | what the player wrote |
| `game` | `name`, `version`, `unity`, `platform`, `buildGuid`, `devBuild`, `editor` |
| `player` | `name`, `steamId`, `profileUrl` |
| `system` | `os`, `cpu`, `cpuCores`, `ramMb`, `gpu`, `gpuVendor`, `gpuVersion`, `vramMb`, `graphicsApi`, `resolution`, `fullscreen`, `quality`, `language` |
| `session` | `scene`, `scenes`, `playTime` (seconds since launch), `timeUtc`, `afterCrash` |
| `saves` | `current` (the save in use), `files` (what is in saves.zip), `skipped`, `roots` |
| `custom` | game-specific lines added by the game (mode, seed, level…) |
| `crashes` | names of attached crash folders |

## Analysing a report

1. Read the task text and look at the screenshot; restate the bug in one sentence.
2. Check `game.version` against the current project version — the bug may already be fixed. `git log` between the two versions helps.
3. In `Player.log.txt` search for `Exception`, `Error`, `NullReference`, `Assert`, and for the last lines before the report was sent (the report is made at the very end of the log). Stack traces name the scripts to open.
4. `session.afterCrash == true` or a `crashes/` folder: read `crashes/*/error.log` first (it has the native stack), then `Player-prev.log.txt`.
5. Look for hardware patterns only when the log points there (GPU vendor, `graphicsApi`, low `vramMb`, unusual `resolution`).
6. Say clearly what is evidence from the files and what is a guess.

## Reproducing on the player's save

The developer does this in the editor: **Bug Reports ▸ select the report ▸ ▶ Graj na tym save**. It backs up the developer's own saves, installs the player's, writes `Library/RubensBugReports/replay.json` and enters play mode; `BugReplay.IsActive` is then true in game code. **Przywróć moje save'y** undoes it.

An agent with editor control (Unity MCP) can do the same from code:

```csharp
var settings = RubensGames.BugReporting.BugReporterSettings.Instance;
string folder = RubensGames.BugReporting.Editor.BugReplayTools.ReportFolder(settings.boardId, "BUG-12");
var report = RubensGames.BugReporting.MiniJson.Obj(RubensGames.BugReporting.MiniJson.Deserialize(
    System.IO.File.ReadAllText(System.IO.Path.Combine(folder, "report.json"))));
RubensGames.BugReporting.Editor.BugReplayTools.InstallSaves(settings, folder, settings.boardId, "BUG-12", report);
UnityEditor.EditorApplication.isPlaying = true;
// when finished:
RubensGames.BugReporting.Editor.BugReplayTools.RestoreSaves(settings);
```

`InstallSaves` replaces the developer's local save files (they are kept in `Library/RubensBugReports/_my-saves-backup` until `RestoreSaves`). Tell the developer before doing it, and always restore afterwards.

Saves can also be inspected without installing: they are plain files in `saves/root0/…`. If they are encrypted or binary, use the game's own save code to read them.

## Closing the loop

- Write the findings as a comment on the task (`task_update` with `comment`) and move it to the right column (`planned`, `progress`, `testing`, `done`).
- Do not delete report tasks on your own: deleting the task permanently deletes the report files from the server. Leave that to the team.
- When a fix is made, mention the task id in the commit message.
