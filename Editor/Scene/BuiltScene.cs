using System.Collections.Generic;
using NovelForge.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NovelForge.Editor
{
    public enum PanelOpenerPlace { Title, Menu, None }

    // A game's own additions to a generated scene: found by type, run on every build, before the scene is saved.
    public interface INovelSceneExtension
    {
        void Extend(BuiltScene scene);
    }

    // What a generated scene is made of, for a game's INovelSceneExtension and for tests.
    public class BuiltScene
    {
        private readonly List<NovelPanel> _addedPanels = new();

        public NovelSetup Setup { get; internal set; }
        public NovelTheme Theme => Setup.theme;
        public NovelUiKit Kit { get; internal set; }
        public Scene Scene { get; internal set; }
        public Canvas Canvas { get; internal set; }
        public RectTransform PanelsRoot { get; internal set; }
        public RectTransform TitleRoot { get; internal set; }
        public RectTransform TitleColumn { get; internal set; }
        public RectTransform MenuColumn { get; internal set; }
        public NovelFlow Flow { get; internal set; }
        public NovelRunner Runner { get; internal set; }
        public GameObject Game { get; internal set; }
        // Set its speaker to choose the line the scene picture is taken at.
        public NovelShotTour ShotTour { get; internal set; }
        internal DialogueBuilder.Result Dialogue { get; set; }
        internal LayoutProfile.AreaHeight[] AreaHeights { get; set; }

        // A panel like the built-in ones, in the flow, with a close button that ends up last in its column. Put
        // what it shows in `column`. A Title or Menu place adds a button there that opens it.
        public NovelPanel AddPanel(string name, string heading, PanelOpenerPlace place, out RectTransform column)
        {
            NovelPanel panel = Kit.Panel(name, PanelsRoot, heading, true, out column);
            Kit.CloseButton(panel, column, Kit.Caption(nameof(NovelCaptions.back)));
            Flow.panels = Append(Flow.panels, panel);
            _addedPanels.Add(panel);
            RectTransform openerParent = place == PanelOpenerPlace.Title ? TitleColumn : place == PanelOpenerPlace.Menu ? MenuColumn : null;
            if (openerParent != null)
            {
                var opener = new NovelFlow.PanelOpener { button = Kit.Button(name + "Button", openerParent, heading), panel = panel };
                // Exit and Resume stay the last in their columns.
                Transform last = place == PanelOpenerPlace.Title ? Flow.exitButton.transform : Flow.menuPanel.closeButton.transform;
                opener.button.transform.SetSiblingIndex(last.GetSiblingIndex());
                Flow.openers = Append(Flow.openers, opener);
            }
            return panel;
        }

        // Extensions fill their columns after AddPanel; the close button goes under what they added.
        internal void FinishAddedPanels()
        {
            foreach (NovelPanel panel in _addedPanels)
                panel.closeButton.transform.SetAsLastSibling();
        }

        private static T[] Append<T>(T[] items, T item)
        {
            var longer = new T[items.Length + 1];
            items.CopyTo(longer, 0);
            longer[items.Length] = item;
            return longer;
        }
    }
}
