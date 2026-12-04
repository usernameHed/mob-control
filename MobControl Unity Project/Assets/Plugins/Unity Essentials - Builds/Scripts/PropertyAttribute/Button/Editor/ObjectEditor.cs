

namespace UnityEssentials.Builds.propertyAttribute.button.editor
{
    using UnityEditor;
    using UnityEditor.UIElements;
    using UnityEngine.UIElements;
    using Object = UnityEngine.Object;

    /// <summary>
    /// Custom inspector for <see cref="UnityEngine.Object"/> including derived classes.
    /// Fallback: used only when no other inspector matches (see <see cref="ButtonsAuspexBridge"/>).
    /// </summary>
    [CustomEditor(typeof(Object), true, isFallback = true)]
    [CanEditMultipleObjects]
    internal class ObjectEditor : Editor
    {
        private ButtonsDrawer _buttonsDrawer;

        private void OnEnable()
        {
            if (target != null)
            {
                _buttonsDrawer = new ButtonsDrawer(target);
            }
        }

        // Uses the UI Toolkit default inspector (same rendering path Unity uses when there is
        // no custom editor at all) instead of the legacy DrawDefaultInspector(), which fails on
        // some custom property drawers (e.g. TranslatableString) that this plugin has no reason
        // to know about.
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);

            if (_buttonsDrawer != null && _buttonsDrawer.Buttons.Count > 0)
            {
                root.Add(new IMGUIContainer(() =>
                {
                    if (targets != null)
                    {
                        _buttonsDrawer.DrawButtons(targets);
                    }
                }));
            }

            return root;
        }
    }
}
