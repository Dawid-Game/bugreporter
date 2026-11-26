using System;
using UnityEngine;
#if RGBR_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace RubensGames.BugReporting
{
    /// <summary>Hotkey check that works with the old Input Manager, the new Input System, or both.</summary>
    static class BugReportInput
    {
        public static bool WasPressed(KeyCode key)
        {
            if (key == KeyCode.None) return false;
#if RGBR_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard != null && TryMap(key, out Key mapped))
            {
                try
                {
                    if (keyboard[mapped].wasPressedThisFrame) return true;
                }
                catch (Exception)
                {
                    // key not present on this keyboard layout
                }
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(key)) return true;
#endif
            return false;
        }

#if RGBR_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        static bool TryMap(KeyCode code, out Key key)
        {
            string name = code.ToString();
            if (name.StartsWith("Alpha", StringComparison.Ordinal)) name = "Digit" + name.Substring(5);
            else if (name.StartsWith("Keypad", StringComparison.Ordinal) && name.Length == 7) name = "Numpad" + name.Substring(6);
            else if (name == "BackQuote") name = "Backquote";
            else if (name == "Return") name = "Enter";
            return Enum.TryParse(name, true, out key) && key != Key.None;
        }
#endif
    }
}
