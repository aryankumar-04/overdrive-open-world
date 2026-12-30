using UnityEditor;

namespace Overdrive.EditorTools
{
    /// <summary>
    /// Superseded by OverdriveMainMenuBuilder (which builds the crisp TMP SDF pause menu,
    /// startup menu, loading screen, and speedometer cleanup in OpenWorld.unity).
    /// </summary>
    public static class OverdriveGtaMenuBuilder
    {
        public static void BuildMenu()
        {
            OverdriveMainMenuBuilder.BuildAll();
        }
    }
}
