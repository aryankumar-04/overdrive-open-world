using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Overdrive.Input;

namespace Overdrive.UI
{
    /// <summary>
    /// Reads real keyboard bindings from CarInputReader's InputActionAsset (OverdriveControls.inputactions)
    /// and formats them into clean keycap label + action description rows for the Controls window.
    /// </summary>
    public static class UIControlsBinder
    {
        public struct BindingEntry
        {
            public string Group;
            public string Keycaps;
            public string ActionLabel;

            public BindingEntry(string group, string keycaps, string actionLabel)
            {
                Group = group;
                Keycaps = keycaps;
                ActionLabel = actionLabel;
            }
        }

        public static List<BindingEntry> GetBindings(CarInputReader reader)
        {
            var asset = reader != null ? reader.InputActionsAsset : null;
            var map = asset != null ? asset.FindActionMap("Driving", false) : null;

            var list = new List<BindingEntry>(16);

            string FindKey(string actionName, string fallback)
            {
                if (map == null) return fallback;
                var action = map.FindAction(actionName, false);
                if (action == null) return fallback;

                var parts = new List<string>();
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    var b = action.bindings[i];
                    if (b.isComposite) continue;
                    string path = b.effectivePath;
                    if (string.IsNullOrEmpty(path)) continue;
                    if (!path.StartsWith("<Keyboard>")) continue;
                    string nice = FormatKeyPath(path);
                    if (!string.IsNullOrEmpty(nice) && !parts.Contains(nice))
                        parts.Add(nice);
                }
                return parts.Count > 0 ? string.Join(" / ", parts) : fallback;
            }

            string FindAxisKeys(string actionName, string fallback)
            {
                if (map == null) return fallback;
                var action = map.FindAction(actionName, false);
                if (action == null) return fallback;

                var neg = new List<string>();
                var pos = new List<string>();
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    var b = action.bindings[i];
                    if (!b.isPartOfComposite) continue;
                    if (string.IsNullOrEmpty(b.effectivePath) || !b.effectivePath.StartsWith("<Keyboard>")) continue;
                    string nice = FormatKeyPath(b.effectivePath);
                    if (b.name == "negative" && !neg.Contains(nice)) neg.Add(nice);
                    if (b.name == "positive" && !pos.Contains(nice)) pos.Add(nice);
                }
                if (neg.Count > 0 && pos.Count > 0)
                    return $"{string.Join("/", neg)}  -  {string.Join("/", pos)}";
                return fallback;
            }

            list.Add(new BindingEntry("DRIVING", FindKey("Throttle", "W / UP"), "ACCELERATE"));
            list.Add(new BindingEntry("DRIVING", FindKey("Brake", "S / DOWN"), "BRAKE / REVERSE"));
            list.Add(new BindingEntry("DRIVING", FindAxisKeys("Steer", "A/D  -  LEFT/RIGHT"), "STEER"));
            list.Add(new BindingEntry("DRIVING", FindKey("Handbrake", "SPACE"), "HANDBRAKE"));
            list.Add(new BindingEntry("DRIVING", FindKey("Reset", "R"), "RESET CAR TO ROAD"));

            list.Add(new BindingEntry("CAMERA & CAR", FindKey("Camera", "C"), "CYCLE CAMERA"));
            list.Add(new BindingEntry("CAMERA & CAR", "MOUSE", "ORBIT CAMERA (FREE VIEW)"));
            list.Add(new BindingEntry("CAMERA & CAR", FindKey("EngineToggle", "I"), "ENGINE START / STOP"));
            list.Add(new BindingEntry("CAMERA & CAR", FindKey("Headlights", "L"), "HEADLIGHTS ON / OFF"));
            list.Add(new BindingEntry("CAMERA & CAR", FindKey("HighBeam", "F"), "HIGH BEAM FLASH (HOLD)"));
            list.Add(new BindingEntry("CAMERA & CAR", FindKey("Horn", "H"), "HORN (HOLD)"));

            list.Add(new BindingEntry("MENU", FindKey("Pause", "ESC"), "PAUSE / BACK"));
            list.Add(new BindingEntry("MENU", FindKey("Map", "M"), "OPEN / CLOSE MAP"));
            list.Add(new BindingEntry("MENU", "F3", "TOGGLE FPS COUNTER"));

            return list;
        }

        private static string FormatKeyPath(string path)
        {
            string raw = path.Replace("<Keyboard>/", string.Empty).Trim();
            return raw.ToLowerInvariant() switch
            {
                "uparrow" => "UP",
                "downarrow" => "DOWN",
                "leftarrow" => "LEFT",
                "rightarrow" => "RIGHT",
                "escape" => "ESC",
                "space" => "SPACE",
                "enter" => "ENTER",
                "backspace" => "BKSP",
                _ => raw.ToUpperInvariant()
            };
        }
    }
}
