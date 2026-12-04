namespace UnityEssentials.Builds.propertyAttribute.button.editor
{
    using System;
    using System.Reflection;
    using UnityEditor;
    using Object = UnityEngine.Object;

    /// <summary>
    /// When the Auspex inspector is in the project, it is the default inspector of every object
    /// and <see cref="ObjectEditor"/> is never shown. This registers the buttons to be drawn under it.
    /// Done by reflection: this plugin does not depend on Auspex.
    /// </summary>
    [InitializeOnLoad]
    internal static class ButtonsAuspexBridge
    {
        static ButtonsAuspexBridge()
        {
            Type inspector = Type.GetType("GIB.Auspex.AuspexInspector, AuspexAttributes.Editor");
            MethodInfo register = inspector?.GetMethod("RegisterExternalDrawer", BindingFlags.Public | BindingFlags.Static);
            if (register == null)
            {
                return;
            }
            Func<Object, Action<Object[]>> factory = CreateDrawer;
            register.Invoke(null, new object[] { factory });
        }

        private static Action<Object[]> CreateDrawer(Object target)
        {
            ButtonsDrawer drawer = new ButtonsDrawer(target);
            if (drawer.Buttons.Count == 0)
            {
                return (null);
            }
            return (targets => drawer.DrawButtons(targets));
        }
    }
}
