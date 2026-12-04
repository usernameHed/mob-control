#if UNITY_6000_3_OR_NEWER
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEssentials.Peek.Options;

namespace UnityEssentials.Peek.toolbarExtent
{
    [InitializeOnLoad]
    internal static class PeekToolbarState
    {
        internal const string PREVIOUS_ICON = "◀";
        internal const string NEXT_ICON = "►";

        internal const string PATH_OPEN = "Unity Essentials/Peek Open";
        internal const string PATH_PREVIOUS = "Unity Essentials/Peek Previous";
        internal const string PATH_NEXT = "Unity Essentials/Peek Next";
        internal const string PATH_COUNT = "Unity Essentials/Peek Count";

        internal static MainToolbarButton openButton;
        internal static MainToolbarButton previousButton;
        internal static MainToolbarButton nextButton;
        internal static MainToolbarLabel countLabel;

        static PeekToolbarState()
        {
            Selection.selectionChanged += RefreshDisplay;
        }

        internal static bool HasSelection()
        {
            return PeekSaveDatas.Instance != null && PeekSerializeObject.SelectedObjectsCount != 0;
        }

        internal static MainToolbarContent BuildCountContent()
        {
            if (PeekSaveDatas.Instance == null)
            {
                return new MainToolbarContent("-/-", "There is no previously selected object");
            }
            int count = PeekSerializeObject.SelectedObjectsCount;
            bool hasSelection = count != 0;
            string text = hasSelection ? (PeekSerializeObject.CurrentIndex + 1) + "/" + count : "-/-";
            string tooltip = hasSelection ? "Currently viewing selection " + text : "There is no previously selected object";
            return new MainToolbarContent(text, tooltip);
        }

        internal static void GoToPrevious()
        {
            if (PeekSaveDatas.Instance == null) return;
            if (Selection.objects.Length != 0)
            {
                PeekLogic.AddToIndex(-1);
            }
            PeekLogic.ForceSelection(PeekSerializeObject.SelectedObjectsIndex(PeekSerializeObject.CurrentIndex));
            RefreshDisplay();
        }

        internal static void GoToNext()
        {
            if (PeekSaveDatas.Instance == null) return;
            PeekLogic.AddToIndex(1);
            PeekLogic.ForceSelection(PeekSerializeObject.SelectedObjectsIndex(PeekSerializeObject.CurrentIndex));
            RefreshDisplay();
        }

        internal static void RefreshDisplay()
        {
            bool hasSelection = HasSelection();

            if (previousButton != null)
            {
                previousButton.enabled = hasSelection;
                MainToolbar.Refresh(PATH_PREVIOUS);
            }
            if (nextButton != null)
            {
                nextButton.enabled = hasSelection;
                MainToolbar.Refresh(PATH_NEXT);
            }
            if (countLabel != null)
            {
                countLabel.content = BuildCountContent();
                MainToolbar.Refresh(PATH_COUNT);
            }
        }

        internal static void PopulateSharedMenu(UnityEngine.UIElements.DropdownMenu menu)
        {
            menu.AppendAction("Settings", _ => SettingsService.OpenProjectSettings(UnityEssentialsPreferences.NAME_PREFERENCE));
        }
    }

    internal static class PeekOpenToolbarElement
    {
        [MainToolbarElement(PeekToolbarState.PATH_OPEN, defaultDockPosition = MainToolbarDockPosition.Left, defaultDockIndex = 0)]
        static MainToolbarElement CreateElement()
        {
            Texture2D icon = EditorGUIUtility.IconContent(PeekToolbarDrawer.OPEN_EDITOR_WINDOW_ICON).image as Texture2D;
            PeekToolbarState.openButton = new MainToolbarButton(
                new MainToolbarContent("", icon, "Open the Peek window"),
                PeekLogic.ManageOpenPeekEditorWindow);
            PeekToolbarState.openButton.displayed = true;
            PeekToolbarState.openButton.populateContextMenu = PeekToolbarState.PopulateSharedMenu;
            return PeekToolbarState.openButton;
        }
    }

    internal static class PeekPreviousToolbarElement
    {
        [MainToolbarElement(PeekToolbarState.PATH_PREVIOUS, defaultDockPosition = MainToolbarDockPosition.Left, defaultDockIndex = 1)]
        static MainToolbarElement CreateElement()
        {
            PeekToolbarState.previousButton = new MainToolbarButton(new MainToolbarContent(PeekToolbarState.PREVIOUS_ICON, "Go to previous selection"), PeekToolbarState.GoToPrevious);
            PeekToolbarState.previousButton.displayed = true;
            PeekToolbarState.previousButton.enabled = PeekToolbarState.HasSelection();
            PeekToolbarState.previousButton.populateContextMenu = PeekToolbarState.PopulateSharedMenu;
            return PeekToolbarState.previousButton;
        }
    }

    internal static class PeekNextToolbarElement
    {
        [MainToolbarElement(PeekToolbarState.PATH_NEXT, defaultDockPosition = MainToolbarDockPosition.Left, defaultDockIndex = 2)]
        static MainToolbarElement CreateElement()
        {
            PeekToolbarState.nextButton = new MainToolbarButton(new MainToolbarContent(PeekToolbarState.NEXT_ICON, "Go to next selection"), PeekToolbarState.GoToNext);
            PeekToolbarState.nextButton.displayed = true;
            PeekToolbarState.nextButton.enabled = PeekToolbarState.HasSelection();
            PeekToolbarState.nextButton.populateContextMenu = PeekToolbarState.PopulateSharedMenu;
            return PeekToolbarState.nextButton;
        }
    }

    internal static class PeekCountToolbarElement
    {
        [MainToolbarElement(PeekToolbarState.PATH_COUNT, defaultDockPosition = MainToolbarDockPosition.Left, defaultDockIndex = 3)]
        static MainToolbarElement CreateElement()
        {
            PeekToolbarState.countLabel = new MainToolbarLabel(PeekToolbarState.BuildCountContent());
            PeekToolbarState.countLabel.displayed = true;
            PeekToolbarState.countLabel.populateContextMenu = PeekToolbarState.PopulateSharedMenu;
            return PeekToolbarState.countLabel;
        }
    }
}
#else
using UnityEditor;

namespace UnityEssentials.Peek.toolbarExtent
{
    [InitializeOnLoad]
    public class ToolsButton
    {
        private static PeekTool _peekTool = new PeekTool();
        public static PeekTool PeekTool { get { return (_peekTool); } }

        static ToolsButton()
        {
            _peekTool.Init();
            ToolbarExtender.LeftToolbarGUI.Add(_peekTool.DisplaySliderLeft);
            ToolbarExtender.RightToolbarGUI.Add(_peekTool.DisplaySliderRight);
        }
    }
}
#endif
