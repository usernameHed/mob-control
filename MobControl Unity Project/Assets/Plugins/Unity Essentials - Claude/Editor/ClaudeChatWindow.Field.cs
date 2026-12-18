using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The question box with a long question: past 3 lines the text takes the box's whole width and the buttons go to a
    /// row under it (the tools on the left, Stop / Send on the right), as in the dashboard's chat. Up to 3 lines it stays
    /// one row. The buttons keep their place among the field's children (other parts insert theirs next to them): they
    /// are only placed absolutely in the bottom row. The lines are counted at the one-row width, so the switch never
    /// flips back and forth.
    /// </summary>
    public partial class ClaudeChatWindow
    {
        private const int TALL_AFTER_LINES = 3;
        private const float ROW = 30f, PAD = 4f;
        private bool _tallField;
        private string _fitKey;

        private void HookFieldFit(VisualElement field)
        {
            field.RegisterCallback<GeometryChangedEvent>(_ => FitField());
            field.schedule.Execute(FitField).Every(300); // buttons shown or hidden (Stop, record, talk again) move the row
        }

        private void FitField()
        {
            VisualElement field = _input?.parent;
            TextElement text = _input?.Q<TextElement>();
            if (field == null || text == null || float.IsNaN(field.contentRect.width) || field.contentRect.width <= 0)
            {
                return;
            }
            float side = 0f;
            foreach (VisualElement child in field.Children())
            {
                if (child != _input && child.resolvedStyle.display != DisplayStyle.None)
                {
                    side += child.layout.width + child.resolvedStyle.marginLeft + child.resolvedStyle.marginRight;
                }
            }
            float width = field.contentRect.width - side - 16f; // the box's margins and padding
            string value = _input.value ?? "";
            string key = value.Length + "|" + value.GetHashCode() + "|" + (int)width;
            if (key != _fitKey)
            {
                _fitKey = key;
                float line = text.MeasureTextSize("Ag", 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).y;
                float height = value.Length == 0 ? 0 : text.MeasureTextSize(value + (value.EndsWith("\n") ? " " : ""), width, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined).y;
                bool tall = line > 0 && height > line * (TALL_AFTER_LINES + 0.5f);
                if (tall != _tallField)
                {
                    _tallField = tall;
                    field.EnableInClassList("field-tall", tall);
                    if (!tall)
                    {
                        foreach (VisualElement child in field.Children())
                        {
                            child.style.position = StyleKeyword.Null;
                            child.style.left = StyleKeyword.Null;
                            child.style.right = StyleKeyword.Null;
                            child.style.bottom = StyleKeyword.Null;
                        }
                    }
                }
            }
            if (_tallField)
            {
                PlaceBottomRow(field);
            }
        }

        /// <summary>The tools before the text from the left, the buttons after it from the right, all on the bottom row</summary>
        private void PlaceBottomRow(VisualElement field)
        {
            int at = field.IndexOf(_input);
            float left = PAD;
            for (int i = 0; i < at; i++)
            {
                left += Place(field[i], left, true);
            }
            float right = PAD;
            for (int i = field.childCount - 1; i > at; i--)
            {
                right += Place(field[i], right, false);
            }
        }

        private static float Place(VisualElement child, float x, bool fromLeft)
        {
            if (child.resolvedStyle.display == DisplayStyle.None)
            {
                return (0f);
            }
            child.style.position = Position.Absolute;
            child.style.left = fromLeft ? x : StyleKeyword.Null;
            child.style.right = fromLeft ? StyleKeyword.Null : x;
            child.style.bottom = PAD + System.Math.Max(0f, (ROW - child.layout.height) / 2f);
            return (child.layout.width + child.resolvedStyle.marginLeft + child.resolvedStyle.marginRight);
        }
    }
}
