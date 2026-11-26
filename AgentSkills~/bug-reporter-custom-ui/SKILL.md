---
name: bug-reporter-custom-ui
description: Restyles or replaces the in-game bug report window of the Rubens Bug Reporter package so it matches this game's look — custom USS theme, custom UXML layout, or a fully custom window (uGUI or UI Toolkit) implementing IBugReportView. Use when asked to change how the bug report window looks, where it sits, its fonts, colours, texts or animations.
---

# Custom look for the bug report window

The window must feel like part of the game, not a debug tool. Look at the game's existing menus first (fonts, panel shapes, button states, colours, spacing) and reuse those assets rather than inventing a new style.

Never edit files inside `Packages/com.rubensgames.bugreporter` — packages are read-only and updates would overwrite the change. Everything below is done with assets in `Assets/` assigned in `Assets/Resources/RubensBugReporterSettings.asset` (section *Look of the window*).

Pick the lightest option that achieves the look.

## Option 1 — USS theme (colours, fonts, sizes)

Create `Assets/UI/BugReport/BugReportTheme.uss` and assign it to **Custom Style**. It is added after the default sheet, so same-specificity rules win. The default sheet is `Runtime/Resources/RubensBugReporter/BugReportStyle.uss` — read it for the full list of classes.

```css
.rgbr-root {
    --rgbr-overlay: rgba(10, 6, 20, 0.8);
    --rgbr-panel: rgb(32, 20, 48);
    --rgbr-panel-border: rgb(255, 196, 0);
    --rgbr-field: rgb(18, 10, 30);
    --rgbr-field-border: rgb(90, 70, 130);
    --rgbr-text: rgb(255, 244, 220);
    --rgbr-text-dim: rgb(190, 170, 210);
    --rgbr-accent: rgb(255, 196, 0);
    --rgbr-accent-text: rgb(30, 20, 0);
    --rgbr-radius: 0px;
}

.rgbr-window {
    -unity-font-definition: url("project://database/Assets/Fonts/GameFont SDF.asset");
    border-width: 3px;
}

.rgbr-heading { font-size: 40px; -unity-text-align: upper-center; }
.rgbr-button--primary:hover { scale: 1.04 1.04; }
```

Useful hooks: `.rgbr-window` gets `rgbr-state-editing`, `rgbr-state-sending`, `rgbr-state-sent` or `rgbr-state-failed`; the status line gets `rgbr-status--error` / `rgbr-status--ok`. Text inputs are styled through `.rgbr-field > .unity-base-field__input`.

The panel scales with screen height against a 1920×1080 reference, so sizes in px are 1080p pixels.

## Option 2 — UXML layout

Copy `Runtime/Resources/RubensBugReporter/BugReportWindow.uxml` to `Assets/UI/BugReport/`, rearrange it and assign it to **Custom Layout**. The code finds elements by `name`; every element is optional, so remove what the design does not need:

| name | type | role |
|---|---|---|
| `rgbr-root` | VisualElement | full-screen backdrop |
| `rgbr-window` | VisualElement | the panel; receives the state classes |
| `rgbr-heading`, `rgbr-intro` | Label | texts from settings |
| `rgbr-title-label`, `rgbr-title` | Label, TextField | required field |
| `rgbr-description-label`, `rgbr-description` | Label, TextField (multiline) | description |
| `rgbr-email-row`, `rgbr-email-label`, `rgbr-email` | VisualElement, Label, TextField | hidden when `showEmailField` is off |
| `rgbr-screenshot` | Image (or VisualElement) | preview of the captured screenshot |
| `rgbr-include-screenshot` | Toggle | lets the player leave the screenshot out |
| `rgbr-attachments-info` | Label | what is sent — keep it visible (privacy) |
| `rgbr-status` | Label | validation errors, progress, result |
| `rgbr-progress`, `rgbr-progress-fill` | VisualElement | upload bar (fill width is set in %) |
| `rgbr-privacy`, `rgbr-cancel`, `rgbr-send` | Button | actions |

Texts are written into these elements at runtime from `settings.texts` (and `BugReporter.Localize`), so do not hard-code translated strings in the UXML. Extra decorative elements and extra USS classes are fine.

## Option 3 — fully custom window

For a uGUI window, animations, or a design that does not fit the default structure. Implement `IBugReportView` on a component, put it on a prefab and assign the prefab to **Custom View Prefab** (the reporter instantiates it on open and expects the view to destroy itself in `Hide`). Or set `BugReporter.ViewFactory` to build the view in code.

The session object holds all state; the view only draws it:

```csharp
using RubensGames.BugReporting;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GameBugReportWindow : MonoBehaviour, IBugReportView
{
    [SerializeField] TMP_InputField title, description, email;
    [SerializeField] RawImage screenshot;
    [SerializeField] Toggle includeScreenshot;
    [SerializeField] TMP_Text status;
    [SerializeField] Slider progress;
    [SerializeField] Button send, cancel;

    BugReportSession session;

    public void Show(BugReportSession s)
    {
        session = s;
        title.text = s.Draft.Title;
        email.text = s.Draft.Email;                       // remembered from the previous report
        email.gameObject.SetActive(s.Settings.showEmailField);
        screenshot.texture = s.ScreenshotPreview;         // may be null
        title.onValueChanged.AddListener(v => s.Draft.Title = v);
        description.onValueChanged.AddListener(v => s.Draft.Description = v);
        email.onValueChanged.AddListener(v => s.Draft.Email = v);
        title.onValueChanged.AddListener(_ => s.ClearError());      // drop a stale validation message
        includeScreenshot.onValueChanged.AddListener(v => s.Draft.IncludeScreenshot = v);
        send.onClick.AddListener(s.Submit);               // validates, sends, reports through Changed
        cancel.onClick.AddListener(() => { if (s.State != BugReportState.Sending) s.Close(); });
        s.Changed += Refresh;
        Refresh();
    }

    public void Hide()
    {
        if (session != null) session.Changed -= Refresh;
        Destroy(gameObject);
    }

    void Refresh()
    {
        bool editable = session.State == BugReportState.Editing || session.State == BugReportState.Failed;
        title.interactable = description.interactable = email.interactable = send.interactable = editable;
        send.gameObject.SetActive(session.State != BugReportState.Sent);
        status.text = session.StatusText;
        status.color = session.StatusIsError ? Color.red : Color.white;
    }

    void Update()
    {
        if (session == null || session.State != BugReportState.Sending) return;
        status.text = session.SendingText();              // "Preparing…" / "Sending… 42%"
        progress.value = session.Progress;                // 0..1
    }
}
```

Rules for a custom view:

- The game is usually paused (`Time.timeScale == 0`): animate with unscaled time (`Animator.updateMode = UnscaledTime`, `DOTween.SetUpdate(true)`).
- After `State == Sent` show `StatusText` (it contains the report id) and turn Cancel into Close; do not close automatically before the player has read it.
- After `Failed` keep the form filled in so the player can retry with `Submit()`.
- Keep the list of what is sent (`session.Texts.Get("attachmentsInfo")`) and the privacy link (`session.Settings.privacyUrl`) on screen.
- Use `session.Texts.Get("send")`, `Get("cancel")`, `Get("close")`, `Get("titleLabel")`… for labels so translation keeps working.
- The screenshot is taken before `Show` is called, so the window can never appear in it.

## Texts and translation

Default texts are fields of `BugReportTexts` in the settings asset. For a localised game hook the game's own system once at startup:

```csharp
BugReporter.Localize = (key, english) => Loc.Get("bugreport." + key, english);
```

Keys are the field names: `heading`, `intro`, `titleLabel`, `descriptionLabel`, `emailLabel`, `includeScreenshot`, `attachmentsInfo`, `privacy`, `send`, `cancel`, `close`, `preparing`, `sending`, `sent`, `failed`, `errorTitle`, `errorDescription`, `errorEmail`, `errorNetwork`, `errorTooMany`, `errorTooLarge`, `errorServer`, `errorNotConfigured`.

## Check the result

Enter play mode and open the window (F8 or the game's button) at the game's smallest and largest supported resolutions. Go through each state: empty title (validation error), sending (progress), sent, and failed (set a wrong `serverUrl` temporarily, then put it back). Confirm keyboard focus starts in the title field and Escape closes the window.
