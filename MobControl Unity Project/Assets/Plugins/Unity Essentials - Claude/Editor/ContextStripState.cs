using System.Collections.Generic;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// What the person hid in the editor context strip (the whole strip, or single chips), kept in an editor-only object
    /// so that Undo / Redo bring a hidden chip back; written to EditorPrefs after each change (EditorContextStrip).
    /// </summary>
    internal class ContextStripState : ScriptableObject
    {
        public bool HiddenAll;
        public List<string> Hidden = new List<string>();
    }
}
