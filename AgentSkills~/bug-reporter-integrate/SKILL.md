---
name: bug-reporter-integrate
description: Wires the Rubens Bug Reporter package (com.rubensgames.bugreporter) into this Unity game — settings, opening the report window, telling it where the save files are and which save is current, extra report data, and loading a reported save in the editor. Use when asked to add, configure or fix bug reporting in the game.
---

# Integrating Rubens Bug Reporter

The package lives in `Packages/com.rubensgames.bugreporter` (namespace `RubensGames.BugReporting`). It sends player bug reports to a task board on the studio server and lets developers start the game in the editor on the player's save. Read `README.md` in the package for the overview.

A good integration means: a report always carries the save that reproduces what the player saw, the task says what the player was doing, and "Play on this save" in the editor lands the developer in the same place.

## 1. Check the setup

- `Assets/Resources/RubensBugReporterSettings.asset` must exist with `boardId` and `submitKey` filled in. Only a human can create it: `Tools ▸ Rubens Bug Reporter ▸ Setup` (it needs their login). If it is missing, ask them to run Setup, then continue.
- Do not invent or edit `boardId` / `submitKey` by hand.

## 2. Open the window

The hotkey (`settings.hotkey`, default F8) works out of the box. Add a button in the pause / main menu as well:

```csharp
using RubensGames.BugReporting;

public void OnReportBugClicked() => BugReporter.Open();
```

While the window is open the game keeps running its `Update` loops (only `Time.timeScale` is set to 0 when `pauseWhileOpen` is on). Typing in the form must not trigger gameplay or menu shortcuts, so gate the game's input:

```csharp
if (BugReporter.IsOpen) return;          // in input handlers
BugReporter.Opened += () => playerInput.DeactivateInput();
BugReporter.Closed += () => playerInput.ActivateInput();
```

If the game already pauses or shows its own cursor, turn off `pauseWhileOpen` / `showCursorWhileOpen` in the settings instead of fighting them.

## 3. Save files

First find out how this game saves: search for `persistentDataPath`, `File.Write`, `PlayerPrefs`, and the save system package in `Packages/manifest.json`.

- **Files under `Application.persistentDataPath`** (the common case): the default settings already send everything there except logs and the `Unity/` folder. Narrow it with `saveRoots` (sub folder, `searchPattern`) and `saveExcludes` if the folder holds caches or large files that are not saves. Limit: `maxSavesMb`.
- **Files elsewhere**: add a `saveRoots` entry with `kind = AbsolutePath` (environment variables such as `%USERPROFILE%` are expanded).
- **Not files** (PlayerPrefs, cloud-only data): dump them in the `Collecting` event with `draft.AddSaveEntry("prefs.json", bytes)`. They land in `saves.zip` under `extra/` and are not restored automatically in the editor — add editor code for that if needed.

Tell the reporter which save is current, and flush the game state before the report is made so the save matches the screen:

```csharp
[RuntimeInitializeOnLoadMethod]
static void HookBugReporter()
{
    BugReporter.CurrentSaveProvider = () => SaveSystem.CurrentSlotPath;   // full path, file name or slot label
    BugReporter.Opening += () => SaveSystem.SaveNow();                    // only if saving mid-game is safe
}
```

Return a full file path when the slot is a file: the editor then maps it to the same file on the developer's machine. If the game has a single save set with no slots, `CurrentSaveProvider` is not needed.

Do not call `SaveNow()` from `Opening` if the game only saves at checkpoints and a mid-level save would corrupt progress — in that case attach the live state as an extra file instead (step 4).

## 4. Extra data in the task

Anything that helps reproduce: game mode, level, seed, difficulty, active event.

```csharp
BugReporter.Collecting += draft =>
{
    draft.Custom["Mode"] = GameMode.Current.ToString();          // shown as a line in the task
    draft.Custom["Seed"] = World.Seed.ToString();
    draft.AddFile("state.json", Encoding.UTF8.GetBytes(json));  // separate attachment; txt log json zip png jpg dmp
};
BugReporter.SetCustomField("Branch", SteamApps.GetCurrentBetaName());   // added to every report
```

`Collecting` runs on the main thread right before sending. Keep it fast and never let it throw for a missing object — the report must still go out.

## 5. Player identity

Steamworks.NET and Facepunch.Steamworks are detected by reflection; nothing to do when Steam is initialised. For another platform or a custom account system:

```csharp
BugReporter.SetPlayer(displayName, steamId64AsString);   // steam id may be ""
```

## 6. Replaying a report in the editor

`Tools ▸ Rubens Bug Reporter ▸ Bug Reports ▸ ▶ Graj na tym save` copies the player's saves over the local ones (after backing them up) and enters play mode. The files are in place before the first scene loads. If the game picks a slot at startup, honour the reported one:

```csharp
if (BugReplay.IsActive && BugReplay.CurrentSave != "")
    SaveSystem.LoadSlot(BugReplay.CurrentSave);     // full local path when the game reported a file, else the reported label
```

`BugReplay.Report` is the parsed `report.json` (`MiniJson.Str(MiniJson.Obj(BugReplay.Report, "custom"), "Seed")`), so custom fields from step 4 can restore mode, seed or level. `BugReplay` is always inactive in builds.

If the game normally boots through a menu, consider skipping straight into gameplay when `BugReplay.IsActive`, using `session.scene` from the report.

## 7. Verify

1. Enter play mode, press the hotkey, send a report. The window must not be visible in the attached screenshot.
2. In `Tools ▸ Rubens Bug Reporter ▸ Bug Reports` the report appears; check that `saves.zip` lists the expected files and the current save is marked with ★.
3. Use **▶ Graj na tym save** and confirm the game loads the reported state, then **Przywróć moje save'y**.
4. Delete the test task on the board (this also deletes the report files on the server).

## Reference

| API | Purpose |
|---|---|
| `BugReporter.Open()` / `Open(draft)` / `Close()` / `IsOpen` | window control |
| `BugReporter.Opening`, `Opened`, `Closed`, `Collecting`, `Sent` | lifecycle events |
| `BugReporter.CurrentSaveProvider` | which save is current |
| `BugReporter.SetCustomField`, `SetPlayer`, `Localize`, `ViewFactory` | extra data, identity, translation, custom window |
| `BugReporter.TryGetNewCrash(out folder)` + `settings.askAfterCrash` | offer a report after a crash |
| `BugReportSender.SendAsync(draft, settings)` | send without any window (automatic reports) |
| `BugReplay.IsActive`, `CurrentSave`, `TaskId`, `Report`, `ReportFolder` | editor replay state |
| `BugReporterSettings` | all options, with tooltips |
